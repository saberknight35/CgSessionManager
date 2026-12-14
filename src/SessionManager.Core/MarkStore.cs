using System.Collections.Immutable;
using System.Text.Json;

namespace SessionManager.Core;

/// <summary>
/// Keeps the marks of deleted chats in their own JSON file, because every import replaces the whole file of the
/// <see cref="SnapshotStore"/>. Unlike that file, this one cannot be made again by importing.
/// </summary>
public sealed class MarkStore(string path)
{
    // Version 1 had only marks by the user, without the list of checked deletions.
    private const int FormatVersion = 2;

    private static readonly JsonSerializerOptions Json = new()
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true
    };

    private readonly string _unfinished = path + ".new";

    /// <summary>Returns no marks if nothing has been marked yet. A damaged file is put aside, never overwritten.</summary>
    /// <exception cref="InvalidDataException">
    /// The file was damaged or from another version, and is now put aside. New marks can be saved. The message can be shown.
    /// </exception>
    /// <exception cref="IOException">The file cannot be used now, for example because it is locked or the disk is full.</exception>
    /// <exception cref="UnauthorizedAccessException">Windows does not allow using the file.</exception>
    public DeletedMarks Load()
    {
        if (!File.Exists(path))
        {
            return DeletedMarks.None;
        }

        try
        {
            var content = JsonSerializer.Deserialize<Content>(File.ReadAllBytes(path), Json);
            var verified = content is { Version: 1 } ? [] : content?.Verified;
            if (content is not { Version: 1 or FormatVersion } || verified is null
                || !verified.All(id => id is not null && content.Marks.ContainsKey(id)))
            {
                throw new JsonException("Unfamiliar format.");
            }

            return new DeletedMarks(content.Marks.ToImmutableDictionary(StringComparer.Ordinal))
            {
                Verified = verified.ToImmutableHashSet(StringComparer.Ordinal)
            };
        }
        catch (JsonException ex)
        {
            var aside = AsidePath(path);
            File.Move(path, aside);
            throw new InvalidDataException(
                "Your \"I deleted this\" marks are damaged or from another version of this app, so the marked chats are back in "
                + $"the list. The old file was kept as {Path.GetFileName(aside)}.", ex);
        }
    }

    /// <summary>
    /// Changes the marks that are in the file now, and returns the result. The app may be open twice, so marks that were
    /// loaded earlier can be out of date, and saving those would lose the marks of the other window. If this fails or the
    /// app is closed, the old marks are still there.
    /// </summary>
    /// <inheritdoc cref="Load" path="/exception"/>
    public DeletedMarks Update(Func<DeletedMarks, DeletedMarks> change)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var turn = WaitForTurn();
        var marks = change(Load());
        Save(marks);
        return marks;
    }

    /// <summary>Only one window can have this file open. Windows deletes it when it is closed, even after a crash.</summary>
    private FileStream WaitForTurn()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1,
                    FileOptions.DeleteOnClose);
            }
            catch (Exception ex) when (attempt < 100 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(50);
            }
        }
    }

    private void Save(DeletedMarks marks)
    {
        try
        {
            using (var file = File.Create(_unfinished))
            {
                JsonSerializer.Serialize(file, new Content(FormatVersion, marks.Imports.ToDictionary(), [.. marks.Verified]), Json);
                file.Flush(flushToDisk: true);
            }

            File.Move(_unfinished, path, overwrite: true);
        }
        finally
        {
            File.Delete(_unfinished);
        }
    }

    /// <summary>A free name next to a damaged file.</summary>
    internal static string AsidePath(string path)
    {
        var aside = path + ".damaged";
        for (var number = 2; File.Exists(aside); number++)
        {
            aside = $"{path}.damaged{number}";
        }

        return aside;
    }

    /// <param name="Marks">The marked chat IDs, each with the time of the import in which it was marked.</param>
    /// <param name="Verified">The marked chat IDs whose deletion the app checked on the site.</param>
    private sealed record Content(
        int Version, Dictionary<string, DateTimeOffset> Marks, IReadOnlyList<string>? Verified = null);
}
