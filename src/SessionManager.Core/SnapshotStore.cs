using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace SessionManager.Core;

/// <param name="ImportedAt">When the export was imported, not when OpenAI made it (D8).</param>
public sealed record Snapshot(ImportedExport Export, DateTimeOffset ImportedAt);

/// <summary>
/// Keeps the last imported export in a SQLite file, as plain text. It is a cache: it can always be made again by importing,
/// and it cannot restore anything in the account. Every save replaces the whole file, so nothing else may be kept in it.
/// </summary>
public sealed class SnapshotStore(string path)
{
    private const long FormatVersion = 1;

    internal static readonly JsonSerializerOptions Json = new()
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };

    private readonly string _unfinished = path + ".new";

    /// <summary>Returns null if nothing has been imported yet.</summary>
    /// <exception cref="InvalidDataException">The file is damaged or from another version. The message can be shown.</exception>
    /// <exception cref="IOException">The file cannot be used now, for example because it is locked.</exception>
    public Snapshot? Load()
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return Read();
        }
        // 1: a table or column is missing. 11: the file is malformed. 26: the file is not a SQLite file.
        catch (Exception ex) when (ex is JsonException or SqliteException { SqliteErrorCode: 1 or 11 or 26 })
        {
            throw new InvalidDataException(
                "The saved chat list is damaged or from another version of this app. Import your export again.", ex);
        }
        catch (SqliteException ex)
        {
            throw new IOException($"The saved chat list cannot be opened: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Replaces the saved export, even if the old one is damaged. The new file takes the place of the old one only when it
    /// is complete, so if this fails or the app is closed, the old one is still there.
    /// </summary>
    /// <exception cref="InvalidDataException">A chat is too long to save. The message can be shown.</exception>
    /// <exception cref="IOException">The file cannot be written, for example because the disk is full.</exception>
    /// <exception cref="UnauthorizedAccessException">Windows does not allow writing here, or the old file is in use.</exception>
    public void Save(Snapshot snapshot)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        DeleteUnfinished();
        try
        {
            Write(snapshot);
            File.Move(_unfinished, path, overwrite: true);
        }
        catch (SqliteException ex)
        {
            throw new IOException($"The chat list cannot be saved: {ex.Message}", ex);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidDataException("The chat list cannot be saved because a chat is too long.", ex);
        }
        finally
        {
            DeleteUnfinished();
        }
    }

    private Snapshot Read()
    {
        using var connection = Open(path, SqliteOpenMode.ReadOnly);
        using var transaction = connection.BeginTransaction(deferred: true);
        using var versionCommand = Command(connection, "PRAGMA user_version");
        if (versionCommand.ExecuteScalar() is not FormatVersion)
        {
            throw new JsonException("Unfamiliar format version.");
        }

        using var infoCommand = Command(connection, "SELECT info FROM snapshot");
        var infoText = infoCommand.ExecuteScalar() as string;
        using var checksumCommand = Command(connection, "SELECT checksum FROM snapshot");
        var expected = checksumCommand.ExecuteScalar() as string;

        using var checksum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var info = Deserialize<Info>(infoText, checksum);
        var chats = new List<Conversation>();
        using var chatCommand = Command(connection, "SELECT payload FROM conversation ORDER BY position");
        using var rows = chatCommand.ExecuteReader();
        while (rows.Read())
        {
            chats.Add(Deserialize<Conversation>(rows.GetValue(0) as string, checksum));
        }

        // SQLite does not notice every damaged byte, and a changed ID or status could point at the wrong chat.
        return Finish(checksum) == expected
            ? new Snapshot(new ImportedExport(chats, info.Skipped, info.Files, info.MissingParts), info.ImportedAt)
            : throw new JsonException("The checksum does not match.");
    }

    private void Write(Snapshot snapshot)
    {
        using var connection = Open(_unfinished, SqliteOpenMode.ReadWriteCreate);
        using var transaction = connection.BeginTransaction();
        using var createCommand = Command(connection, $"""
            CREATE TABLE snapshot (info TEXT NOT NULL, checksum TEXT NOT NULL);
            CREATE TABLE conversation (position INTEGER PRIMARY KEY, id TEXT NOT NULL UNIQUE, payload TEXT NOT NULL);
            PRAGMA user_version = {FormatVersion};
            """);
        createCommand.ExecuteNonQuery();

        using var checksum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var export = snapshot.Export;
        var info = Serialize(
            new Info(snapshot.ImportedAt.ToUniversalTime(), export.Skipped, export.Files, export.MissingParts), checksum);

        using var chatCommand = Command(connection, "INSERT INTO conversation (id, payload) VALUES ($id, $payload)");
        var id = chatCommand.Parameters.Add("$id", SqliteType.Text);
        var payload = chatCommand.Parameters.Add("$payload", SqliteType.Text);
        foreach (var chat in export.Conversations)
        {
            id.Value = chat.Id;
            payload.Value = Serialize(chat, checksum);
            chatCommand.ExecuteNonQuery();
        }

        using var infoCommand = Command(connection, "INSERT INTO snapshot (info, checksum) VALUES ($info, $checksum)");
        infoCommand.Parameters.AddWithValue("$info", info);
        infoCommand.Parameters.AddWithValue("$checksum", Finish(checksum));
        infoCommand.ExecuteNonQuery();
        transaction.Commit();
    }

    private void DeleteUnfinished()
    {
        File.Delete(_unfinished);
        File.Delete(_unfinished + "-journal");
    }

    internal static SqliteConnection Open(string file, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = file,
            Mode = mode,
            Pooling = false, // A pooled connection would keep the file open, and it could not be replaced.
            DefaultTimeout = 5
        }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    internal static SqliteCommand Command(SqliteConnection connection, string sql)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        return command;
    }

    private static string Serialize<T>(T value, IncrementalHash checksum)
    {
        var json = JsonSerializer.Serialize(value, Json);
        Add(checksum, json);
        return json;
    }

    private static T Deserialize<T>(string? json, IncrementalHash checksum) where T : class
    {
        if (json is null)
        {
            throw new JsonException("A value is missing.");
        }

        Add(checksum, json);
        return JsonSerializer.Deserialize<T>(json, Json) ?? throw new JsonException("A value is missing.");
    }

    private static void Add(IncrementalHash checksum, string json)
    {
        checksum.AppendData(Encoding.UTF8.GetBytes(json));
        checksum.AppendData([0]);
    }

    private static string Finish(IncrementalHash checksum) => Convert.ToHexString(checksum.GetHashAndReset());

    private sealed record Info(
        DateTimeOffset ImportedAt, int Skipped, IReadOnlyList<string> Files, IReadOnlyList<string> MissingParts);
}
