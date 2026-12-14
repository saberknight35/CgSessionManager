using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace SessionManager.Core;

/// <param name="Conversations">One entry per chat ID.</param>
/// <param name="Skipped">Records that could not be read (D5).</param>
/// <param name="Files">Names of the conversation files that were read, so the result can say so (D15).</param>
/// <param name="MissingParts">
/// Gaps in the part numbers, such as "1" or "3-7". If there are any, warn that the list is incomplete (D17).
/// A missing last part, or a missing part 0, cannot be noticed.
/// </param>
public sealed record ImportedExport(
    IReadOnlyList<Conversation> Conversations,
    int Skipped,
    IReadOnlyList<string> Files,
    IReadOnlyList<string> MissingParts);

/// <summary>Reads a whole export: the ZIP file, or the conversation JSON files taken out of it.</summary>
public static partial class ExportImporter
{
    // Each file is parsed in memory, and the JSON reader cannot hold more than about this much.
    private const long LargestFile = 1_000_000_000;

    private const string DamagedZip = "This ZIP file cannot be read completely. It may be damaged. Try downloading it again.";

    /// <summary>Reads every part that is there, or throws. One unreadable part fails the whole import.</summary>
    /// <exception cref="InvalidDataException">The export is damaged or is not a ChatGPT export. The message can be shown.</exception>
    /// <exception cref="IOException">A file cannot be opened or read.</exception>
    /// <exception cref="UnauthorizedAccessException">Windows does not allow reading a file.</exception>
    public static ImportedExport Read(string path)
    {
        var isZip = Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase);
        var chats = new List<Conversation>();
        var skipped = 0;
        var files = new List<string>();
        foreach (var (name, content) in isZip ? ReadZip(path) : ReadJson(path))
        {
            chats.AddRange(content.Conversations);
            skipped += content.Skipped;
            files.Add(name);
        }

        if (chats.Count == 0)
        {
            throw new InvalidDataException("No readable chats were found in this export.");
        }

        return new ImportedExport(WithoutDuplicates(chats), skipped, files, MissingParts(files));
    }

    private static IEnumerable<(string Name, ParsedExport Content)> ReadZip(string path)
    {
        using var zip = OpenZip(path);
        var entries = zip.Entries.Where(e => PartNumber(e.Name) is not null).ToList();
        if (entries.Count == 0)
        {
            throw new InvalidDataException("This ZIP file has no conversations file. Choose the ZIP file from OpenAI.");
        }

        // Two folders could be two exports, perhaps from two accounts.
        if (entries.Select(e => e.FullName[..^e.Name.Length]).Distinct().Count() > 1)
        {
            throw new InvalidDataException("This ZIP file has conversations files in more than one folder.");
        }

        foreach (var entry in InOrder(entries, e => e.Name))
        {
            CheckUndamaged(entry);
            yield return (entry.Name, Parse(entry.Name, entry.Length, entry.Open));
        }
    }

    private static ZipArchive OpenZip(string path)
    {
        var file = File.OpenRead(path);
        try
        {
            var zip = new ZipArchive(file, ZipArchiveMode.Read);
            _ = zip.Entries; // Reads the list of files now, so that damage to it shows up here.
            return zip;
        }
        catch (Exception ex) when (IsZipDamage(ex))
        {
            file.Dispose();
            throw new InvalidDataException(DamagedZip, ex);
        }
    }

    /// <summary>
    /// Compares the content with the checksum in the ZIP file. ZipArchive does not, and damaged content can still be valid
    /// JSON, which could turn a project chat into a standalone one.
    /// </summary>
    private static void CheckUndamaged(ZipArchiveEntry entry)
    {
        CheckSize(entry.Name, entry.Length);
        uint checksum;
        try
        {
            using var content = entry.Open();
            checksum = Crc32.Compute(content);
        }
        catch (Exception ex) when (IsZipDamage(ex))
        {
            throw new InvalidDataException(DamagedZip, ex);
        }

        if (checksum != entry.Crc32)
        {
            throw new InvalidDataException(DamagedZip);
        }
    }

    // Impossible sizes and positions in a damaged ZIP file give the last two.
    private static bool IsZipDamage(Exception ex) => ex is InvalidDataException or IOException or ArgumentException;

    private static IEnumerable<(string Name, ParsedExport Content)> ReadJson(string path)
    {
        var chosen = new FileInfo(path);

        // Other files in an export also hold lists with chat IDs, and would look like a list of empty chats.
        if (!chosen.Name.StartsWith("conversations", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Choose the ZIP file from OpenAI, or the conversations JSON file from it.");
        }

        if (!chosen.Exists)
        {
            throw new FileNotFoundException("The file no longer exists.", chosen.FullName);
        }

        // A numbered file is one part of an export, so the other parts next to it are read too (D15).
        var files = PartNumber(chosen.Name) >= 0
            ? InOrder(chosen.Directory!.EnumerateFiles().Where(f => PartNumber(f.Name) >= 0), f => f.Name)
            : [chosen];
        foreach (var file in files)
        {
            yield return (file.Name, Parse(file.Name, file.Length, file.OpenRead));
        }
    }

    private static List<T> InOrder<T>(IEnumerable<T> files, Func<T, string> name)
    {
        var parts = files.OrderBy(f => PartNumber(name(f))).ToList();
        if (parts.Select(f => PartNumber(name(f))).Distinct().Count() < parts.Count)
        {
            throw new InvalidDataException("Two conversations files have the same number, so they may be from different exports.");
        }

        return parts;
    }

    private static List<string> MissingParts(List<string> files)
    {
        var missing = new List<string>();
        var expected = 1; // Numbering may start at 0 or 1.
        foreach (var part in files.Select(PartNumber).OfType<int>().Where(p => p >= 0))
        {
            if (part > expected)
            {
                missing.Add(part - 1 == expected ? $"{expected}" : $"{expected}-{part - 1}");
            }

            expected = part + 1;
        }

        return missing;
    }

    private static void CheckSize(string name, long length)
    {
        // A damaged ZIP file can give a negative size.
        if (length is < 0 or > LargestFile)
        {
            throw TooLarge(name);
        }
    }

    private static InvalidDataException TooLarge(string name, Exception? cause = null) =>
        new($"{name}: The file is too large for this app.", cause);

    private static ParsedExport Parse(string name, long length, Func<Stream> open)
    {
        CheckSize(name, length);
        try
        {
            using var stream = open();
            return ExportParser.Parse(stream);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"{name}: {ex.Message}", ex);
        }
        catch (OutOfMemoryException ex)
        {
            throw TooLarge(name, ex);
        }
    }

    /// <summary>The number of a part, -1 for a plain conversations.json, or null for any other file.</summary>
    private static int? PartNumber(string name)
    {
        var match = ConversationsFile().Match(name);
        return !match.Success ? null
            : match.Groups["part"].Success ? int.Parse(match.Groups["part"].Value, CultureInfo.InvariantCulture)
            : -1;
    }

    /// <summary>
    /// Keeps the most recently updated copy of each chat, and the first copy if they are equally recent. If copies differ
    /// on where the chat belongs or whether it is archived, that becomes unknown (D16).
    /// </summary>
    private static List<Conversation> WithoutDuplicates(List<Conversation> chats)
    {
        var result = new List<Conversation>();
        var positions = new Dictionary<string, int>();
        foreach (var chat in chats)
        {
            if (positions.TryAdd(chat.Id, result.Count))
            {
                result.Add(chat);
            }
            else
            {
                var other = result[positions[chat.Id]];
                var kept = IsNewer(chat, other) ? chat : other;
                var sameMembership = chat.Membership == other.Membership;
                result[positions[chat.Id]] = kept with
                {
                    Membership = sameMembership ? kept.Membership : Membership.Unknown,
                    ProjectId = sameMembership ? kept.ProjectId : null,
                    Archived = chat.Archived == other.Archived ? kept.Archived : null
                };
            }
        }

        return result;
    }

    // Without an update time, the last message stands in for it. An unknown date is older than any known one.
    private static bool IsNewer(Conversation chat, Conversation other)
    {
        var order = Nullable.Compare(chat.Updated ?? chat.LastMessage, other.Updated ?? other.LastMessage);
        return order > 0 || (order == 0 && Nullable.Compare(chat.LastMessage, other.LastMessage) > 0);
    }

    [GeneratedRegex(@"^conversations([-_]?(?<part>[0-9]{1,9}))?\.json$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ConversationsFile();
}
