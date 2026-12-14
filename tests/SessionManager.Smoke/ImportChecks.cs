using System.IO.Compression;
using SessionManager.Core;

namespace SessionManager.Smoke;

/// <summary>ZIP files and split exports, built in a temp folder from synthetic records.</summary>
internal static class ImportChecks
{
    private static string _folder = "";

    public static void Run()
    {
        var root = Directory.CreateTempSubdirectory("SessionManager.Smoke-");
        try
        {
            _folder = root.FullName;
            ZipChecks();
            JsonChecks();
            DuplicateChecks();
            RefusalChecks();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void ZipChecks()
    {
        Reads("one file", Zip(("conversations.json", Chats("a", "b")), ("user.json", "{}")), "a,b", "conversations.json");
        Reads("parts in number order",
            Zip(("conversations-10.json", Chats("c")), ("conversations-2.json", Chats("b")), ("conversations-000.json", Chats("a"))),
            "a,b,c", "conversations-000.json,conversations-2.json,conversations-10.json");
        Reads("inside a folder", Zip(("export/Conversations.JSON", Chats("a"))), "a", "Conversations.JSON");
        Reads("other files left out",
            Zip(("conversations.json", Chats("a")), ("shared_conversations.json", Chats("b")),
                ("message_feedback.json", Chats("c")), ("conversations-old.json", Chats("d"))),
            "a", "conversations.json");
        Reads("one empty part", Zip(("conversations-0.json", "[]"), ("conversations-1.json", Chats("a"))), "a",
            "conversations-0.json,conversations-1.json");

        var skipped = ExportImporter.Read(
            Zip(("conversations-0.json", """[{"id":"a"},{}]"""), ("conversations-1.json", """[null,{"title":"no ID"}]""")));
        Test.Check("import: skipped records are added up", 3, skipped.Skipped);
        Test.Check("import: readable chats next to skipped ones", 1, skipped.Conversations.Count);

        void Misses(string name, string expected, params string[] files) =>
            Test.Check($"missing parts: {name}", expected, string.Join(",",
                ExportImporter.Read(Zip([.. files.Select(f => (f, Chats(f)))])).MissingParts));

        Misses("none from 0", "", "conversations-000.json", "conversations-001.json");
        Misses("none from 1", "", "conversations-1.json", "conversations-2.json");
        Misses("plain file", "", "conversations.json");
        Misses("plain file and parts", "", "conversations.json", "conversations-1.json");
        Misses("one in the middle", "1", "conversations-000.json", "conversations-002.json");
        Misses("several", "1-2,4", "conversations-3.json", "conversations-5.json");
    }

    private static void JsonChecks()
    {
        var parts = Files(("conversations-000.json", Chats("a")), ("conversations-001.json", Chats("b")),
            ("conversations.json", Chats("c")), ("user.json", "{}"));
        Reads("a chosen part brings the other parts", Path.Combine(parts, "conversations-001.json"), "a,b",
            "conversations-000.json,conversations-001.json");
        Reads("a plain file is read alone", Path.Combine(parts, "conversations.json"), "c", "conversations.json");

        var copy = Files(("conversations (1).json", Chats("a")), ("conversations-000.json", Chats("b")));
        Reads("a renamed download is read alone", Path.Combine(copy, "conversations (1).json"), "a", "conversations (1).json");
    }

    private static void DuplicateChecks()
    {
        void Keeps(string name, string expected, params string[] copies)
        {
            var parts = copies.Select((c, i) => ($"conversations-{i}.json", $"[{c}]")).ToArray();
            var chat = ExportImporter.Read(Zip(parts)).Conversations;
            Test.Check($"duplicate: {name}, count", 1, chat.Count);
            Test.Check($"duplicate: {name}", expected, chat[0].Title);
        }

        Keeps("latest update first", "new", Copy("new", 200, 10), Copy("old", 100, 20));
        Keeps("latest update last", "new", Copy("old", 100, 20), Copy("new", 200, 10));
        Keeps("same update, later message", "new", Copy("old", 100, 10), Copy("new", 100, 20));
        Keeps("tie", "first", Copy("first", 100, 10), Copy("second", 100, 10));
        Keeps("no dates", "first", Copy("first", null, null), Copy("second", null, null));
        Keeps("no update times", "new", Copy("old", null, 10), Copy("new", null, 20));
        Keeps("one update time missing", "new", Copy("old", 100, 10), Copy("new", null, 200));
        Keeps("three copies", "new", Copy("old", 100, 10), Copy("new", 300, 10), Copy("middle", 200, 10));
        Keeps("in one file", "new", Copy("old", 100, 10) + "," + Copy("new", 200, 10));

        void Says(string name, Membership membership, bool? archived, params string[] fields)
        {
            var records = string.Join(",", fields.Select(f => $"{{\"id\":\"x\",{f}}}"));
            var chat = ExportImporter.Read(Zip(("conversations.json", $"[{records}]"))).Conversations.Single();
            Test.Check($"copies: {name}, membership", membership, chat.Membership);
            Test.Check($"copies: {name}, archived", archived, chat.Archived);
            Test.Check($"copies: {name}, project ID", membership == Membership.InferredProject, chat.ProjectId is not null);
        }

        const string standalone = """ "gizmo_id":null,"is_archived":false,"update_time":200 """;
        const string project = """ "gizmo_id":"g-p-1","is_archived":false """;
        Says("same", Membership.InferredStandalone, false, standalone, standalone);
        Says("same project", Membership.InferredProject, false, project, project);
        Says("one in a project", Membership.Unknown, false, standalone, project);
        Says("one in a project, listed first", Membership.Unknown, false, project, standalone);
        Says("one archived", Membership.InferredStandalone, null, standalone, """ "gizmo_id":null,"is_archived":true """);
        Says("a third copy does not settle it", Membership.Unknown, false, standalone, project, standalone);

        Reads("case of an ID matters", Zip(("conversations.json", Chats("a", "A"))), "a,A", "conversations.json");
    }

    private static void RefusalChecks()
    {
        const string cutOff = """[{"id":"b"}""";
        Refused("one damaged part", Zip(("conversations-0.json", Chats("a")), ("conversations-1.json", cutOff)),
            "conversations-1.json");
        Refused("one damaged part in a folder",
            Path.Combine(Files(("conversations-0.json", Chats("a")), ("conversations-1.json", cutOff)), "conversations-0.json"),
            "conversations-1.json");
        Refused("no readable record", Zip(("conversations.json", "[{},null]")), "No readable chats");
        Refused("empty list", Zip(("conversations.json", "[]")), "No readable chats");
        Refused("ZIP without conversations", Zip(("user.json", "{}")), "no conversations file");
        Refused("two folders", Zip(("a/conversations.json", Chats("a")), ("b/conversations.json", Chats("b"))),
            "more than one folder");
        Refused("another export file", Path.Combine(Files(("message_feedback.json", Chats("a"))), "message_feedback.json"),
            "Choose the ZIP file");

        Refused("two files with the same number",
            Zip(("conversations-0.json", Chats("a")), ("conversations_000.json", Chats("b"))), "the same number");

        var notZip = Path.Combine(Files(("export.zip", "not a ZIP")), "export.zip");
        Refused("not a ZIP", notZip, "cannot be read completely");

        var whole = File.ReadAllBytes(Zip(("conversations.json", Chats("a"))));
        File.WriteAllBytes(notZip, whole[..(whole.Length / 2)]);
        Refused("cut-off ZIP", notZip, "cannot be read completely");

        // The damaged text is still valid JSON, so only the checksum gives it away.
        var damaged = File.ReadAllBytes(
            Zip(CompressionLevel.NoCompression, ("conversations.json", """[{"id":"a","gizmo_id":"g-p-1"}]""")));
        var project = damaged.AsSpan().IndexOf("g-p-1"u8);
        Test.Check("import: test ZIP holds plain text", true, project > 0);
        damaged[project + 2] = (byte)'q';
        File.WriteAllBytes(notZip, damaged);
        Refused("changed content", notZip, "cannot be read completely");

        // The position of the entry, in the list at the end of the ZIP file, points outside the file.
        damaged[project + 2] = (byte)'p';
        var list = damaged.AsSpan().LastIndexOf("PK\u0001\u0002"u8);
        damaged.AsSpan(list + 42, 4).Fill(0x7F);
        File.WriteAllBytes(notZip, damaged);
        Refused("impossible position", notZip, "cannot be read completely");

        Test.Check("checksum: standard test value", 0xCBF43926, Crc32.Compute(new MemoryStream("123456789"u8.ToArray())));

        Missing("plain file", Path.Combine(_folder, "conversations.json"));
        Missing("ZIP", Path.Combine(_folder, "missing.zip"));
        Missing("numbered file next to other parts",
            Path.Combine(Files(("conversations-000.json", Chats("a"))), "conversations-001.json"));
    }

    private static void Missing(string name, string path)
    {
        var missing = false;
        try
        {
            ExportImporter.Read(path);
        }
        catch (IOException)
        {
            missing = true;
        }

        Test.Check($"import: missing {name} is an IOException", true, missing);
    }

    private static void Reads(string name, string path, string ids, string files)
    {
        var result = ExportImporter.Read(path);
        Test.Check($"import: {name}, chats", ids, string.Join(",", result.Conversations.Select(c => c.Id)));
        Test.Check($"import: {name}, files", files, string.Join(",", result.Files));
    }

    private static void Refused(string name, string path, string message)
    {
        var shown = "";
        try
        {
            ExportImporter.Read(path);
        }
        catch (InvalidDataException ex)
        {
            shown = ex.Message;
        }

        Test.Check($"import: {name} is refused with '{message}'", true, shown.Contains(message, StringComparison.Ordinal));
    }

    private static string Chats(params string[] ids) => $"[{string.Join(",", ids.Select(id => $"{{\"id\":\"{id}\"}}"))}]";

    private static string Copy(string title, int? updated, int? message) => $$"""
        {"id":"x","title":"{{title}}","update_time":{{updated?.ToString() ?? "null"}},"current_node":"1","mapping":{"1":{
          "message":{"author":{"role":"user"},"create_time":{{message?.ToString() ?? "null"}},"content":{"parts":["Hi"]} },
          "parent":null} } }
        """;

    private static string Files(params (string Name, string Text)[] files)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_folder, Guid.NewGuid().ToString())).FullName;
        foreach (var (name, text) in files)
        {
            File.WriteAllText(Path.Combine(folder, name), text);
        }

        return folder;
    }

    private static string Zip(params (string Name, string Text)[] entries) => Zip(CompressionLevel.Optimal, entries);

    private static string Zip(CompressionLevel level, params (string Name, string Text)[] entries)
    {
        var path = Path.Combine(_folder, $"{Guid.NewGuid()}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name, level).Open());
            writer.Write(text);
        }

        return path;
    }
}
