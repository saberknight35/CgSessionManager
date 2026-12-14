using SessionManager.Core;

namespace SessionManager.Smoke;

/// <summary>The "I deleted this" marks: the list, undo, a restart, a later import and a damaged file. In a temp folder.</summary>
internal static class MarkChecks
{
    private static readonly DateTimeOffset FirstImport = new(2026, 12, 14, 20, 30, 15, 123, TimeSpan.FromHours(7));
    private static readonly DateTimeOffset SecondImport = FirstImport.AddTicks(1);

    private static string _folder = "";

    public static void Run(string samplePath)
    {
        var chats = ExportImporter.Read(samplePath).Conversations;
        MarkingChecks(chats);
        LaterImportChecks(chats);
        ReviewChecks(chats);
        AgeChecks();

        var root = Directory.CreateTempSubdirectory("SessionManager.Smoke-");
        try
        {
            _folder = root.FullName;
            RestartChecks(chats);
            FailureChecks();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void MarkingChecks(IReadOnlyList<Conversation> chats)
    {
        var old = Chat(chats, "Old chat");
        var list = List(chats, FirstImport, DeletedMarks.None);
        list.CheckAllShown();
        Test.Check("marks: none at the start", 0, list.MarkedCount);

        var marks = list.Mark(DeletedMarks.None, old);
        Test.Check("marks: nothing changes before the mark is used", MarkState.None, list.StateOf(old));
        list.SetMarks(marks);
        Test.Check("marks: a marked chat stays in the list", "Old chat, New chat, Unknown date", Titles(list.Shown));
        Test.Check("marks: label", "Deleted", Labels.Mark(list.StateOf(old)));
        Test.Check("marks: can be undone", "True,False", $"{list.CanUndoMark(old)},{list.CanUndoMark(Chat(chats, "New chat"))}");
        list.Apply(list.Filter, MarkedFilter.HideMarked);
        Test.Check("marks: a marked chat can be hidden", "New chat, Unknown date", Titles(list.Shown));
        Test.Check("marks: state", MarkState.Deleted, list.StateOf(old));
        Test.Check("marks: count", 1, list.MarkedCount);
        Test.Check("marks: the totals stay the same", new ChatCounts(5, 1, 3, 1, 0), list.Counts);
        Test.Check("marks: the check mark of the marked chat is gone", "New chat, Unknown date; 0",
            $"{Titles(list.CheckedShown)}; {list.HiddenChecked}");

        list.Apply(list.Filter, MarkedFilter.OnlyMarked);
        Test.Check("marks: only marked chats", "Old chat", Titles(list.Shown));
        list.Apply(list.Filter with { Title = "new" }, MarkedFilter.OnlyMarked);
        Test.Check("marks: the other filters still work", "", Titles(list.Shown));

        list.Apply(new ChatFilter(), MarkedFilter.OnlyMarked);
        list.SetChecked(old, true);
        list.CheckAllShown();
        Test.Check("marks: a marked chat cannot be checked", "", Titles(list.CheckedShown));
        list.SetMarks(list.Mark(marks, Chat(chats, "New chat")));
        Test.Check("marks: a second mark keeps the first", "Old chat, New chat", Titles(list.Shown));

        list.SetMarks(marks.Without(old.Id));
        Test.Check("marks: undo takes a chat off the marked ones", "", Titles(list.Shown));
        list.Apply(new ChatFilter());
        Test.Check("marks: undo brings the chat back", "Old chat, New chat, Unknown date", Titles(list.Shown));
        Test.Check("marks: undo leaves no label", MarkState.None, list.StateOf(old));
        Test.Check("marks: undo of a chat without a mark", 0, DeletedMarks.None.Without("x").Imports.Count);
    }

    private static void LaterImportChecks(IReadOnlyList<Conversation> chats)
    {
        var old = Chat(chats, "Old chat");
        var marks = List(chats, FirstImport, DeletedMarks.None).Mark(DeletedMarks.None, old);

        var later = List(chats, SecondImport, marks);
        Test.Check("later import: the chat is back", "Old chat, New chat, Unknown date", Titles(later.Shown));
        Test.Check("later import: state", MarkState.StillInExport, later.StateOf(old));
        Test.Check("later import: not counted as marked", 0, later.MarkedCount);
        Test.Check("later import: label", "Marked as deleted, still in this export", Labels.Mark(later.StateOf(old)));
        Test.Check("later import: no label for other chats", null, Labels.Mark(later.StateOf(Chat(chats, "New chat"))));
        later.Apply(new ChatFilter(), MarkedFilter.OnlyMarked);
        Test.Check("later import: not among the marked ones", "", Titles(later.Shown));

        later.SetMarks(later.Mark(marks, old));
        Test.Check("later import: marked again", "Old chat", Titles(later.Shown));
        Test.Check("later import: marked again, label", "Deleted", Labels.Mark(later.StateOf(old)));

        later.SetMarks(marks.Without(old.Id));
        Test.Check("later import: the label can be removed", MarkState.None, later.StateOf(old));

        // A chat that is missing from one import can be in the next one, for example if an older export is imported.
        var without = List([.. chats.Where(c => c != old)], SecondImport, marks);
        Test.Check("later import: a chat that is gone is not counted", 0, without.MarkedCount);
        Test.Check("marks: IDs are compared exactly", MarkState.None, marks.StateOf(old.Id.ToUpperInvariant() + "X", FirstImport));
    }

    private static void ReviewChecks(IReadOnlyList<Conversation> chats)
    {
        var list = List(chats, FirstImport, DeletedMarks.None);
        var marks = list.Mark(list.Mark(DeletedMarks.None, Chat(chats, "Old chat")), Chat(chats, "Project chat"));
        list.SetMarks(marks);
        var review = list.Review(chats);
        Test.Check("marks: marked chats are no candidates", "New chat", Titles(review.Candidates));
        Test.Check("marks: marked chats stay in the review", "Old chat, Project chat", Titles(review.Deleted));
        Test.Check("marks: marked chats are not listed as excluded either", false,
            review.Excluded.Any(e => e.Chat.Title == "Project chat"));

        // D28: the chat may not be deleted after all.
        var later = List(chats, SecondImport, marks).Review(chats);
        Test.Check("later import: the chat can be a candidate again", true, later.Candidates.Any(c => c.Title == "Old chat"));
        Test.Check("later import: a project chat is still no candidate", false, later.Candidates.Any(c => c.Title == "Project chat"));
    }

    private static void AgeChecks()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(7), "test", "test");
        var import = new DateTimeOffset(2026, 12, 14, 23, 30, 0, TimeSpan.FromHours(7));
        void Age(string expected, TimeSpan later) =>
            Test.Check($"import age after {later}", expected, Labels.ImportAge(import, (import + later).ToUniversalTime(), zone));

        Age("Last import: today", TimeSpan.Zero);
        Age("Last import: today", TimeSpan.FromMinutes(29));
        Age("Last import: yesterday", TimeSpan.FromMinutes(30));
        Age("Last import: yesterday", TimeSpan.FromHours(24));
        Age("Last import: 2 days ago", TimeSpan.FromHours(24.5));
        Age("Last import: 400 days ago", TimeSpan.FromDays(400));
        Age("Last import: 2026-12-14 23:30", TimeSpan.FromDays(-1));
    }

    private static void RestartChecks(IReadOnlyList<Conversation> chats)
    {
        // The same steps as the app: the list and the marks are in two files next to each other.
        var path = NewPath();
        var snapshots = new SnapshotStore(Path.Combine(Path.GetDirectoryName(path)!, "cache.db"));
        var store = new MarkStore(path);
        Test.Check("mark file: nothing marked yet", 0, store.Load().Imports.Count);
        Test.Check("mark file: loading creates no file", false, File.Exists(path));

        var export = new ImportedExport(chats, 0, ["conversations.json"], []);
        snapshots.Save(new Snapshot(export, FirstImport));
        store.Update(_ => List(chats, FirstImport, DeletedMarks.None).Mark(DeletedMarks.None, Chat(chats, "Old chat")));

        ChatList Restart()
        {
            var snapshot = snapshots.Load()!;
            return List(snapshot.Export.Conversations, snapshot.ImportedAt, new MarkStore(path).Load());
        }

        Test.Check("mark file: still marked after a restart", MarkState.Deleted, Restart().StateOf(Chat(chats, "Old chat")));

        snapshots.Save(new Snapshot(export, SecondImport));
        var later = Restart();
        Test.Check("mark file: back with a label after a new import and a restart", MarkState.StillInExport,
            later.StateOf(Chat(chats, "Old chat")));

        store.Update(m => m.Without(Chat(chats, "Old chat").Id));
        Test.Check("mark file: undone after a restart", MarkState.None, Restart().StateOf(Chat(chats, "Old chat")));

        // The marks that were made before bulk delete existed.
        File.WriteAllText(path, """{"Version":1,"Marks":{"a":"2026-12-14T20:30:15.123+07:00"}}""");
        Test.Check("mark file: an older file", "Deleted, 0 checked",
            $"{store.Load().StateOf("a", FirstImport)}, {store.Load().Verified.Count} checked");
        store.Update(m => m.WithVerified("b", FirstImport));
        Test.Check("mark file: an older file keeps its marks", "a,b; b",
            $"{string.Join(",", store.Load().Imports.Keys.Order())}; {string.Join(",", store.Load().Verified)}");

        var odd = DeletedMarks.None.With("It's \"odd\" \0 \U0001F600", FirstImport).With("a", FirstImport).With("A", SecondImport);
        store.Update(_ => odd);
        Test.Check("mark file: odd IDs", true, odd.Imports.All(m => store.Load().Imports[m.Key] == m.Value));
        Test.Check("mark file: no extra marks", 3, store.Load().Imports.Count);

        // Two windows of the app. The second one was already open when the first one saved.
        var path2 = NewPath();
        MarkStore[] windows = [new(path2), new(path2)];
        windows[1].Load();
        windows[0].Update(m => m.With("first", FirstImport));
        Test.Check("mark file: a change returns the marks of both windows", 2,
            windows[1].Update(m => m.With("second", FirstImport)).Imports.Count);
        Parallel.For(0, 20, i => windows[i % 2].Update(m => m.With($"{i}", FirstImport)));
        Test.Check("mark file: changes at the same time are all kept", 22, windows[0].Load().Imports.Count);
        Test.Check("mark file: saves leave no other files", "cache.db,marks.json; marks.json", $"{FileNames(path)}; {FileNames(path2)}");
    }

    private static void FailureChecks()
    {
        var path = NewPath();
        var store = new MarkStore(path);
        store.Update(_ => DeletedMarks.None.With("old", FirstImport));
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Test.Check("mark file: a locked file cannot be loaded", nameof(IOException), Thrown(() => store.Load()));
            Test.Check("mark file: a locked file is not replaced", true, Thrown(() => store.Update(m => m.With("new", FirstImport))) is not null);
        }

        Test.Check("mark file: old marks survive a lock", "old", string.Join(",", store.Load().Imports.Keys));
        Test.Check("mark file: a failed save leaves no files", "marks.json", FileNames(path));

        File.WriteAllText(path + ".new", "unfinished");
        Test.Check("mark file: old marks survive a crash", "old", string.Join(",", store.Load().Imports.Keys));
        store.Update(_ => DeletedMarks.None.With("new", FirstImport));
        Test.Check("mark file: the next save works after a crash", "new", string.Join(",", store.Load().Imports.Keys));

        var damages = new[]
        {
            "", "{", "null", "[]", "{}", """{"Version":1}""", """{"Version":1,"Marks":null}""", """{"Version":2,"Marks":{}}""",
            """{"Version":1,"Marks":{"a":null}}""", """{"Version":1,"Marks":{"a":"soon"}}""", """{"Version":3,"Marks":{},"Verified":[]}""",
            """{"Version":2,"Marks":{},"Verified":["a"]}""", """{"Version":2,"Marks":{},"Verified":[null]}"""
        };
        foreach (var damage in damages)
        {
            File.WriteAllText(path, damage);
            Test.Check($"mark file: damaged by '{damage}'", nameof(InvalidDataException), Thrown(() => store.Load()));
            Test.Check($"mark file: usable again after '{damage}'", 0, store.Load().Imports.Count);
        }

        Test.Check("mark file: every damaged file is kept", damages.Length,
            Directory.GetFiles(Path.GetDirectoryName(path)!, "marks.json.damaged*").Length);
        Test.Check("mark file: the first damaged file is not overwritten", damages[0], File.ReadAllText(path + ".damaged"));
        Test.Check("mark file: the second damaged file is kept", damages[1], File.ReadAllText(path + ".damaged2"));
    }

    private static ChatList List(IReadOnlyList<Conversation> chats, DateTimeOffset importedAt, DeletedMarks marks) =>
        new(chats, importedAt, TimeZoneInfo.Utc, marks);

    private static Conversation Chat(IReadOnlyList<Conversation> chats, string title) => chats.Single(c => c.Title == title);

    private static string Titles(IEnumerable<Conversation> chats) => string.Join(", ", chats.Select(c => c.Title));

    private static string? Thrown(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
    }

    // The folder does not exist yet, as on the first run of the app.
    private static string NewPath() => Path.Combine(_folder, Guid.NewGuid().ToString(), "marks.json");

    private static string FileNames(string path) =>
        string.Join(",", Directory.EnumerateFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName).Order());
}
