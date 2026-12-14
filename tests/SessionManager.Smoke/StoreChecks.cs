using Microsoft.Data.Sqlite;
using SessionManager.Core;

namespace SessionManager.Smoke;

/// <summary>Saving and loading the imported export, in a temp folder.</summary>
internal static class StoreChecks
{
    private static readonly DateTimeOffset ImportedAt = new(2026, 12, 14, 20, 30, 15, 123, TimeSpan.FromHours(7));

    private static string _folder = "";

    public static void Run(string samplePath)
    {
        var root = Directory.CreateTempSubdirectory("SessionManager.Smoke-");
        try
        {
            _folder = root.FullName;
            RoundtripChecks(samplePath);
            FailureChecks();
            DamageChecks();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void RoundtripChecks(string samplePath)
    {
        var path = NewPath();
        var store = new SnapshotStore(path);
        Test.Check("store: nothing saved yet", null, store.Load());
        Test.Check("store: loading creates no file", false, File.Exists(path));

        var sample = ExportImporter.Read(samplePath);
        store.Save(new Snapshot(sample, ImportedAt));
        var loaded = new SnapshotStore(path).Load()!;
        Test.Check("store: sample chats", true, sample.Conversations.SequenceEqual(loaded.Export.Conversations));
        Test.Check("store: import time", ImportedAt, loaded.ImportedAt);
        Test.Check("store: import time is in UTC", TimeSpan.Zero, loaded.ImportedAt.Offset);

        Conversation[] odd =
        [
            new() { Id = "b" },
            new()
            {
                Id = "B", Title = "It's \"odd\" \0 \U0001F600", Membership = Membership.InferredProject, ProjectId = "g-p-1",
                Created = DateTimeOffset.UnixEpoch, Updated = DateTimeOffset.FromUnixTimeMilliseconds(1500),
                LastMessage = DateTimeOffset.MinValue, Archived = true, MessageCount = 3, Transcript = "a\r\n\tb",
                BranchComplete = true
            },
            new() { Id = "a", Archived = false, Membership = Membership.InferredStandalone }
        ];
        store.Save(new Snapshot(new ImportedExport(odd, 4, ["x.json", "y.json"], ["1", "3-7"]), ImportedAt.AddDays(1)));
        loaded = store.Load()!;
        Test.Check("store: a new import replaces the old one, in order", true, odd.SequenceEqual(loaded.Export.Conversations));
        Test.Check("store: skipped", 4, loaded.Export.Skipped);
        Test.Check("store: files", "x.json,y.json", string.Join(",", loaded.Export.Files));
        Test.Check("store: missing parts", "1,3-7", string.Join(",", loaded.Export.MissingParts));
        Test.Check("store: new import time", ImportedAt.AddDays(1), loaded.ImportedAt);
        Test.Check("store: no text of replaced chats is left", false,
            File.ReadAllBytes(path).AsSpan().IndexOf("whetstone"u8) >= 0);
    }

    private static void FailureChecks()
    {
        var path = NewPath();
        var store = new SnapshotStore(path);
        store.Save(Chats("old"));

        // The second chat breaks the unique ID rule.
        Throws<IOException>("a save that fails halfway", "cannot be saved", () => store.Save(Chats("new", "new")));
        Test.Check("store: the old chats survive a failed save", "old", Ids(store));

        using (var other = Connect(path))
        {
            Run(other, "BEGIN EXCLUSIVE");
            Throws<IOException>("loading a locked file", "cannot be opened", () => store.Load());
            Throws<UnauthorizedAccessException>("replacing a locked file", "", () => store.Save(Chats("new")));
        }

        Test.Check("store: the old chats survive a lock", "old", Ids(store));
        Test.Check("store: failed saves leave no files", "cache.db", FileNames(path));

        // What a crash in the middle of a save leaves behind.
        File.WriteAllText(path + ".new", "unfinished");
        File.WriteAllText(path + ".new-journal", "unfinished");
        Test.Check("store: the old chats survive a crash", "old", Ids(store));
        store.Save(Chats("new"));
        Test.Check("store: the next save works after a crash", "new", Ids(store));
        Test.Check("store: the next save cleans up after a crash", "cache.db", FileNames(path));
    }

    private static void DamageChecks()
    {
        void Damaged(string name, Action<string> damage)
        {
            var path = NewPath();
            var store = new SnapshotStore(path);
            store.Save(Chats("old"));
            damage(path);
            Throws<InvalidDataException>($"loading {name}", "Import your export again", () => store.Load());
            store.Save(Chats("new"));
            Test.Check($"store: a new import replaces {name}", "new", Ids(store));
        }

        Damaged("a file that is not a database", p => File.WriteAllText(p, new string('x', 5000)));
        Damaged("an empty file", p => File.WriteAllText(p, ""));
        Damaged("a cut-off file", p =>
        {
            using var file = File.OpenWrite(p);
            file.SetLength(5000);
        });
        Damaged("a file from another version", p => Change(p, "PRAGMA user_version = 2"));
        Damaged("a file without its tables", p => Change(p, "DROP TABLE conversation"));
        Damaged("a file without its import time", p => Change(p, "DELETE FROM snapshot"));
        Damaged("a file without one chat", p => Change(p, "DELETE FROM conversation"));
        Damaged("a chat that is not text", p => Change(p, "UPDATE conversation SET payload = x'00'"));
        Damaged("a chat that is not JSON", p => Change(p, "UPDATE conversation SET payload = '{'"));
        Damaged("a chat without an ID", p => Change(p, "UPDATE conversation SET payload = '{}'"));
        Damaged("a chat with a changed ID", p =>
            Change(p, "UPDATE conversation SET payload = replace(payload, 'old', 'odd')"));
        Damaged("a changed import time", p => Change(p, "UPDATE snapshot SET info = replace(info, '2026', '2025')"));
        Damaged("a missing value", p => Change(p, """
            PRAGMA writable_schema = ON;
            UPDATE sqlite_schema SET sql = replace(sql, 'payload TEXT NOT NULL', 'payload TEXT');
            PRAGMA writable_schema = RESET;
            UPDATE conversation SET payload = NULL;
            """));
    }

    private static Snapshot Chats(params string[] ids) =>
        new(new ImportedExport([.. ids.Select(id => new Conversation { Id = id })], 0, ["conversations.json"], []), ImportedAt);

    private static string Ids(SnapshotStore store) =>
        string.Join(",", store.Load()!.Export.Conversations.Select(c => c.Id));

    private static void Throws<T>(string name, string message, Action action) where T : Exception
    {
        var shown = "nothing thrown";
        try
        {
            action();
        }
        catch (T ex)
        {
            shown = ex.Message;
        }

        Test.Check($"store: {name} says '{message}' ({shown})", true, shown.Contains(message, StringComparison.Ordinal));
    }

    // The folder does not exist yet, as on the first run of the app.
    private static string NewPath() => Path.Combine(_folder, Guid.NewGuid().ToString(), "cache.db");

    private static string FileNames(string path) =>
        string.Join(",", Directory.EnumerateFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName).Order());

    private static void Change(string path, string sql)
    {
        using var connection = Connect(path);
        Run(connection, sql);
    }

    private static SqliteConnection Connect(string path)
    {
        var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        return connection;
    }

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
