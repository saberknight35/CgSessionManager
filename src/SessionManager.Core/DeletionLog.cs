using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SessionManager.Core;

/// <param name="Outcome">Null means that the app was about to confirm the deletion on the site.</param>
public sealed record DeletionLogEntry(
    DateTimeOffset Time, string ChatId, string Title, DeletionOutcome? Outcome, string Reason);

/// <summary>
/// What bulk delete did, one JSON line for each step that matters. Only one run can have the log open, so this also keeps a
/// second window of the app from deleting at the same time.
/// </summary>
public sealed class DeletionLog : IDisposable
{
    private const int SharingViolation = unchecked((int)0x80070020);

    private static readonly JsonSerializerOptions Json = new()
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };

    private readonly FileStream _file;

    private DeletionLog(FileStream file) => _file = file;

    /// <summary>Returns null if another run has the log open.</summary>
    /// <exception cref="IOException">The file cannot be opened for another reason.</exception>
    /// <exception cref="UnauthorizedAccessException">Windows does not allow using the file.</exception>
    public static DeletionLog? TryOpen(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        try
        {
            return new DeletionLog(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read));
        }
        catch (IOException ex) when (ex.HResult == SharingViolation)
        {
            return null;
        }
    }

    /// <summary>The entry is on disk when this returns.</summary>
    public void Write(DeletionLogEntry entry)
    {
        // It starts with a line break, so that a line that was cut off by a crash cannot damage this one.
        _file.Seek(0, SeekOrigin.End);
        _file.Write(Encoding.UTF8.GetBytes($"\n{JsonSerializer.Serialize(entry, Json)}\n"));
        _file.Flush(flushToDisk: true);
    }

    /// <summary>
    /// Finds the chats for which the app stopped between the confirmation and the result, and writes the result that is
    /// known now. Returns those that stay unclear, which the user must check on the site.
    /// </summary>
    /// <param name="marks">Tells which deletions were checked just before the app stopped.</param>
    public IReadOnlyList<DeletionLogEntry> Recover(DeletedMarks marks, DateTimeOffset now)
    {
        var open = new Dictionary<string, DeletionLogEntry>(StringComparer.Ordinal);
        foreach (var entry in Entries())
        {
            open.Remove(entry.ChatId);
            if (entry.Outcome is null)
            {
                open.Add(entry.ChatId, entry);
            }
        }

        var unclear = new List<DeletionLogEntry>();
        foreach (var entry in open.Values)
        {
            if (marks.Verified.Contains(entry.ChatId))
            {
                Write(entry with { Time = now, Outcome = DeletionOutcome.Deleted });
                continue;
            }

            var result = entry with
            {
                Time = now,
                Outcome = DeletionOutcome.Unclear,
                Reason = "The app stopped before it could check the result. Check on the site whether this chat is deleted."
            };
            Write(result);
            unclear.Add(result);
        }

        return unclear;
    }

    public void Dispose() => _file.Dispose();

    private List<DeletionLogEntry> Entries()
    {
        _file.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(_file, Encoding.UTF8, leaveOpen: true);
        var entries = new List<DeletionLogEntry>();
        while (reader.ReadLine() is { } line)
        {
            try
            {
                if (line.Length > 0 && JsonSerializer.Deserialize<DeletionLogEntry>(line, Json) is { } entry)
                {
                    entries.Add(entry);
                }
            }
            catch (JsonException)
            {
                // A crash can cut a line off. The app confirms nothing on the site before its line is complete.
            }
        }

        return entries;
    }
}
