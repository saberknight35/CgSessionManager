using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace SessionManager.Core;

/// <summary>
/// Keeps the imported text of chats that are marked as deleted (D36), as plain text. They need their own file, because every
/// import replaces the whole file of the <see cref="SnapshotStore"/>, and a deleted chat is not in later exports.
/// </summary>
public sealed class DeletedCopyStore(string path)
{
    private const long FormatVersion = 1;

    /// <summary>Returns nothing if no chat was kept yet. A damaged file is put aside, never overwritten.</summary>
    /// <exception cref="InvalidDataException">The file was damaged or from another version, and is now put aside.</exception>
    /// <exception cref="IOException">The file cannot be used now, for example because it is locked.</exception>
    /// <exception cref="UnauthorizedAccessException">Windows does not allow using the file.</exception>
    public IReadOnlyList<Conversation> Load()
    {
        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            return Read();
        }
        // 1: a table or column is missing. 11: the file is malformed. 26: the file is not a SQLite file.
        catch (Exception ex) when (ex is JsonException or SqliteException { SqliteErrorCode: 1 or 11 or 26 })
        {
            var aside = MarkStore.AsidePath(path);
            File.Move(path, aside);
            throw new InvalidDataException(
                "The kept copies of deleted chats are damaged or from another version of this app. "
                + $"The old file was kept as {Path.GetFileName(aside)}.", ex);
        }
        catch (SqliteException ex)
        {
            throw new IOException($"The kept copies of deleted chats cannot be opened: {ex.Message}", ex);
        }
    }

    /// <summary>Adds these chats, or replaces their older copies. Either all of them are on disk after this, or none.</summary>
    /// <exception cref="IOException">The file cannot be written, for example because the disk is full.</exception>
    /// <exception cref="UnauthorizedAccessException">Windows does not allow writing here.</exception>
    public void Save(IEnumerable<Conversation> chats)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        try
        {
            using var connection = SnapshotStore.Open(path, SqliteOpenMode.ReadWriteCreate);
            using var transaction = connection.BeginTransaction();
            using var createCommand = SnapshotStore.Command(connection, $"""
                CREATE TABLE IF NOT EXISTS conversation (id TEXT PRIMARY KEY, payload TEXT NOT NULL);
                PRAGMA user_version = {FormatVersion};
                """);
            createCommand.ExecuteNonQuery();

            using var command = SnapshotStore.Command(
                connection, "INSERT OR REPLACE INTO conversation (id, payload) VALUES ($id, $payload)");
            var id = command.Parameters.Add("$id", SqliteType.Text);
            var payload = command.Parameters.Add("$payload", SqliteType.Text);
            foreach (var chat in chats)
            {
                id.Value = chat.Id;
                payload.Value = JsonSerializer.Serialize(chat, SnapshotStore.Json);
                command.ExecuteNonQuery();
            }

            transaction.Commit();
        }
        catch (SqliteException ex)
        {
            throw new IOException($"The copies of deleted chats cannot be saved: {ex.Message}", ex);
        }
    }

    private List<Conversation> Read()
    {
        // Not read-only, because SQLite may have to undo an unfinished write first.
        using var connection = SnapshotStore.Open(path, SqliteOpenMode.ReadWrite);
        using var versionCommand = SnapshotStore.Command(connection, "PRAGMA user_version");
        if (versionCommand.ExecuteScalar() is not FormatVersion)
        {
            throw new JsonException("Unfamiliar format version.");
        }

        using var command = SnapshotStore.Command(connection, "SELECT payload FROM conversation ORDER BY rowid");
        using var rows = command.ExecuteReader();
        var chats = new List<Conversation>();
        while (rows.Read())
        {
            chats.Add(JsonSerializer.Deserialize<Conversation>(rows.GetString(0), SnapshotStore.Json)
                ?? throw new JsonException("A value is missing."));
        }

        return chats;
    }
}
