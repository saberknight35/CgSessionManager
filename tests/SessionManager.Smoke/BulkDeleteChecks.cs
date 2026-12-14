using SessionManager.Core;

namespace SessionManager.Smoke;

/// <summary>Bulk delete with a fake site: results, stops, the log, the kept copies and the setting. In a temp folder.</summary>
internal static class BulkDeleteChecks
{
    private static readonly DateTimeOffset Import = new(2026, 12, 15, 9, 0, 0, TimeSpan.FromHours(7));
    private static readonly BulkDeleteTiming Fast = new(TimeSpan.FromMilliseconds(500), TimeSpan.Zero, TimeSpan.Zero);
    private static readonly Conversation[] Chats = [.. Enumerable.Range(1, 3).Select(Chat)];

    private static string _folder = "";

    public static void Run()
    {
        ResultChecks();
        StopChecks();
        RefusalChecks();

        var root = Directory.CreateTempSubdirectory("SessionManager.Smoke-");
        try
        {
            _folder = root.FullName;
            RecordChecks();
            LogChecks();
            LaterImportChecks();
            CopyFileChecks();
            SettingChecks();
            ClearChecks();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>What goes wrong at the second of three chats, what each chat gives, and which chats the site deleted.</summary>
    private static void ResultChecks()
    {
        void Gives(string name, string expected, string deleted, Action<FakeSite> change, string reason = "")
        {
            var site = new FakeSite();
            change(site);
            var records = new FakeRecords();
            var results = Go(site, records);
            Test.Check($"bulk delete: {name}", expected, Outcomes(results));
            Test.Check($"bulk delete: {name}, deleted on the site", deleted, string.Join(",", site.Deleted));
            Test.Check($"bulk delete: {name}, marked", Marked(results), string.Join(",", records.Marked));
            Test.Check($"bulk delete: {name}, reason", true, results[1].Reason.Contains(reason, StringComparison.Ordinal));
            Test.Check($"bulk delete: {name}, a copy before every confirmation", true, site.Deleted.All(records.Copied.Contains));
        }

        Gives("all goes well", "Deleted,Deleted,Deleted", "1,2,3", _ => { });

        const string failed = "Deleted,Failed,NotStarted";
        Gives("wrong chat", failed, "1", s => s.Shows = (2, "https://chatgpt.com/c/" + Chats[2].Id), "The site opened another page");
        Gives("front page", failed, "1", s => s.Shows = (2, "https://chatgpt.com/"), "The site opened another page");
        Gives("another site", failed, "1", s => s.Shows = (2, "https://example.com/c/" + Chats[1].Id), "The site opened another page");
        Gives("unclear project", failed, "1", s => s.Project = (2, ProjectSign.Unclear), "in a project");
        Gives("no menu", failed, "1", s => s.Answers[(2, "menu")] = SiteAnswer.ControlMissing, "was not found while choosing Delete");
        Gives("two menus", failed, "1", s => s.Answers[(2, "menu")] = SiteAnswer.ControlAmbiguous, "more than one button");
        Gives("no confirm button", failed, "1", s => s.Answers[(2, "prepare")] = SiteAnswer.ControlMissing, "confirmation window");
        Gives("signed out halfway", failed, "1", s => s.Answers[(2, "open")] = SiteAnswer.SignedOut, "Nobody is signed in");
        Gives("too slow before the confirmation", failed, "1", s => s.Hangs = (2, "menu"), "too long");
        Gives("a crash before the confirmation", failed, "1", s => s.Throws = (2, "prepare"), "boom");
        Gives("page changes at the last moment", failed, "1", s => s.LeavesAfterPrepare = 2, "changed to another page");
        foreach (var answer in Enum.GetValues<SiteAnswer>().Except([SiteAnswer.Ok, SiteAnswer.ChatUnavailable]))
        {
            Gives($"{answer} when opening", failed, "1", s => s.Answers[(2, "open")] = answer, "This chat was not deleted.");
            Gives($"{answer} when checking", "Deleted,Unclear,NotStarted", "1,2", s => s.Answers[(2, "reopen")] = answer, "Check on the site");
        }

        const string skipped = "Deleted,Skipped,Deleted";
        Gives("project chat by its address", skipped, "1,3",
            s => s.Shows = (2, $"https://chatgpt.com/g/g-p-abc-name/c/{Chats[1].Id}"), "in a project");
        Gives("project chat by its page", skipped, "1,3", s => s.Project = (2, ProjectSign.InProject), "in a project");
        Gives("already gone", skipped, "1,3", s => s.Answers[(2, "open")] = SiteAnswer.ChatUnavailable, "cannot open");

        const string unclear = "Deleted,Unclear,NotStarted";
        Gives("too slow after the confirmation", unclear, "1,2", s => s.Hangs = (2, "reopen"), "Check on the site");
        Gives("too slow while confirming", unclear, "1", s => s.Hangs = (2, "confirm"), "Check on the site");
        Gives("the confirmation goes wrong", unclear, "1", s => s.Answers[(2, "confirm")] = SiteAnswer.Offline, "Check on the site");
        Gives("a crash after the confirmation", unclear, "1,2", s => s.Throws = (2, "reopen"), "boom");
        Gives("the chat is still there", unclear, "1,2", s => s.Answers[(2, "reopen")] = SiteAnswer.Ok, "still opens");

        Gives("the chat is gone a little later", "Deleted,Deleted,Deleted", "1,2,3", s => s.StaysFor = (2, BulkDeleteTiming.Checks - 1));
        Gives("the chat is gone too late", unclear, "1,2", s => s.StaysFor = (2, BulkDeleteTiming.Checks), "still opens");
        var slow = new FakeSite { StaysFor = (2, 2) };
        Go(slow, new FakeRecords());
        Test.Check("bulk delete: looking again never deletes again", "1,2,3", string.Join(",", slow.Deleted));
        Test.Check("bulk delete: it looks again at that chat only", "1,1,2,2,2,2,3,3", string.Join(",", slow.Opened));

        // A custom GPT is not a project.
        Gives("custom GPT chat", "Deleted,Deleted,Deleted", "1,2,3", s => s.Shows = (2, $"https://chatgpt.com/g/g-abc/c/{Chats[1].Id}"));

        var late = new FakeSite { Hangs = (1, "menu"), IgnoresCancel = true };
        Go(late, new FakeRecords());
        Thread.Sleep(300);
        Test.Check("bulk delete: a step that took too long is never confirmed", "", string.Join(",", late.Deleted));
    }

    private static void StopChecks()
    {
        void Stops(string name, string expected, string deleted, int chat, string step)
        {
            using var stop = new CancellationTokenSource();
            var site = new FakeSite { Before = (c, s) => { if (c == chat && s == step) { stop.Cancel(); } } };
            var records = new FakeRecords { Before = (c, s) => { if (c == chat && s == step) { stop.Cancel(); } } };
            var results = Go(site, records, stop.Token);
            Test.Check($"stop: {name}", expected, Outcomes(results));
            Test.Check($"stop: {name}, deleted on the site", deleted, string.Join(",", site.Deleted));
            Test.Check($"stop: {name}, reason", "You stopped the run.", results[2].Reason);
        }

        Stops("while opening", "Deleted,NotStarted,NotStarted", "1", 2, "open");
        Stops("while the menu opens", "Deleted,NotStarted,NotStarted", "1", 2, "menu");
        Stops("while the log is written", "Deleted,NotStarted,NotStarted", "1", 2, "about");
        Stops("while confirming", "Deleted,Deleted,NotStarted", "1,2", 2, "confirm");
        Stops("while checking the result", "Deleted,Deleted,NotStarted", "1,2", 2, "reopen");

        using var early = new CancellationTokenSource();
        early.Cancel();
        var untouched = new FakeSite();
        Test.Check("stop: before the start", "NotStarted,NotStarted,NotStarted", Outcomes(Go(untouched, new FakeRecords(), early.Token)));
        Test.Check("stop: before the start, the site is not used", 0, untouched.Steps);
    }

    private static void RefusalChecks()
    {
        var site = new FakeSite();
        var run = new BulkDeleteRun(site, new FakeRecords(), Fast);
        string? Refused(IReadOnlyList<Conversation> chats, int maximum)
        {
            try
            {
                run.RunAsync(chats, maximum, null, default).GetAwaiter().GetResult();
                return null;
            }
            catch (ArgumentException ex)
            {
                return ex.GetType().Name;
            }
        }

        Test.Check("bulk delete: more than the maximum", nameof(ArgumentException), Refused(Chats, 2));
        Test.Check("bulk delete: the same chat twice", nameof(ArgumentException), Refused([Chats[0], Chats[0]], 5));
        Test.Check("bulk delete: refused before anything happens", 0, site.Steps);
        Test.Check("bulk delete: exactly the maximum", null, Refused(Chats, 3));

        void Fails(string step, string expected, string deleted)
        {
            var other = new FakeSite();
            var records = new FakeRecords
            {
                Before = (c, s) => { if (c == 2 && s == step) { throw new IOException("disk full"); } }
            };
            var results = Go(other, records);
            Test.Check($"records: no '{step}'", expected, Outcomes(results));
            Test.Check($"records: no '{step}', deleted on the site", deleted, string.Join(",", other.Deleted));
            Test.Check($"records: no '{step}', reason", true, results[1].Reason.Contains("disk full", StringComparison.Ordinal));
        }

        Fails("candidate", "Deleted,Failed,NotStarted", "1");
        Fails("copy", "Deleted,Failed,NotStarted", "1");
        Fails("about", "Deleted,Failed,NotStarted", "1");
        Fails("mark", "Deleted,Deleted,NotStarted", "1,2");
        Fails("result", "Deleted,Deleted,NotStarted", "1,2");

        var changed = new FakeSite();
        Test.Check("bulk delete: no longer a candidate", "Deleted,Skipped,Deleted",
            Outcomes(Go(changed, new FakeRecords { NotCandidate = 2 })));
        Test.Check("bulk delete: no longer a candidate, never opened", false, changed.Opened.Contains(2));

        var seen = new List<string>();
        new BulkDeleteRun(new FakeSite(), new FakeRecords(), Fast)
            .RunAsync(Chats, 3, new Direct(p => seen.Add($"{(p.IsPause ? "wait " : "")}{p.Number}/{p.Total}:{p.Chat.Title}")), default).GetAwaiter().GetResult();
        Test.Check("bulk delete: progress", "1/3:1,wait 2/3:2,2/3:2,wait 3/3:3,3/3:3", string.Join(",", seen));
    }

    /// <summary>The real files, with the fake site.</summary>
    private static void RecordChecks()
    {
        var files = new Files();
        using (var log = DeletionLog.TryOpen(files.Log)!)
        {
            var records = new DeletionRecords(log, files.Copies, files.Marks, Import);
            Test.Check("records: candidate", true, records.IsCandidate(Chats[0]));
            Test.Check("records: project chat", false, records.IsCandidate(Chats[0] with { Membership = Membership.InferredProject }));

            files.Marks.Update(m => m.With(Chats[2].Id, Import));
            var site = new FakeSite { Answers = { [(2, "open")] = SiteAnswer.ChatUnavailable } };
            Test.Check("records: a chat marked by hand is skipped", "Deleted,Skipped,Skipped", Outcomes(Go(site, records)));
            Test.Check("records: nothing is open after a run", 0, log.Recover(DeletedMarks.None, Import).Count);
        }

        var marks = files.Marks.Load();
        Test.Check("records: the deletion is checked", Chats[0].Id, string.Join(",", marks.Verified));
        Test.Check("records: both marks", 2, marks.Imports.Count);
        Test.Check("records: undo leaves a checked deletion", true, marks.Without(Chats[0].Id).Verified.Contains(Chats[0].Id));
        Test.Check("records: undo removes a mark by hand", MarkState.None, marks.Without(Chats[2].Id).StateOf(Chats[2].Id, Import));
        Test.Check("records: the copy is the same", Chats[0], files.Copies.Load().Single());
    }

    private static void LogChecks()
    {
        var path = new Files().Log;
        void Write(DeletionLog log, Conversation chat, DeletionOutcome? outcome) =>
            log.Write(new DeletionLogEntry(Import, chat.Id, "a \"title\"\nwith \U0001F600", outcome, ""));

        using (var log = DeletionLog.TryOpen(path)!)
        {
            Test.Check("log: only one run at a time", null, DeletionLog.TryOpen(path));
            Write(log, Chats[0], null);
            Write(log, Chats[0], DeletionOutcome.Deleted);
            Write(log, Chats[1], null);
            Write(log, Chats[2], null);
        }

        File.AppendAllText(path, "{\"Time\":\"2026-12");
        using (var log = DeletionLog.TryOpen(path)!)
        {
            // The app stopped after marking the third chat, and before it logged that.
            var marks = DeletedMarks.None.WithVerified(Chats[2].Id, Import);
            var unclear = log.Recover(marks, Import.AddHours(1));
            Test.Check("log: unclear after a crash", Chats[1].Id, string.Join(",", unclear.Select(e => e.ChatId)));
            Test.Check("log: the title survives", "a \"title\"\nwith \U0001F600", unclear[0].Title);
            Test.Check("log: told only once", 0, log.Recover(marks, Import).Count);
        }

        using var again = DeletionLog.TryOpen(path)!;
        Test.Check("log: told only once, also after a restart", 0, again.Recover(DeletedMarks.None, Import).Count);
    }

    /// <summary>The four cases of the table in section 3 of the specification (D35, D36).</summary>
    private static void LaterImportChecks()
    {
        var (byApp, byHand, other) = (Chats[0], Chats[1], Chats[2]);
        var marks = DeletedMarks.None.WithVerified(byApp.Id, Import).With(byHand.Id, Import);
        Conversation[] copies = [byApp, byHand, other];

        var with = new ChatList(Chats, Import.AddDays(1), TimeZoneInfo.Utc, marks, copies);
        Test.Check("later import with the chats: labels", "Deleted; Marked as deleted, still in this export; ", Marks(with, Chats));
        Test.Check("later import with the chats: candidates", "2,3", Titles(with.Review(Chats).Candidates));
        Test.Check("later import with the chats: undo", "False,True,False", string.Join(",", Chats.Select(with.CanUndoMark)));
        with.CheckAllShown();
        with.SetChecked(byApp, true);
        Test.Check("later import with the chats: a deleted chat cannot be checked", "2,3", Titles(with.CheckedShown));
        with.Apply(new ChatFilter(), MarkedFilter.HideMarked);
        Test.Check("later import with the chats: hidden", "2,3", Titles(with.Shown));

        var without = new ChatList([other], Import.AddDays(1), TimeZoneInfo.Utc, marks, copies);
        Test.Check("later import without the chats: listed", "1,2,3", Titles(without.Shown));
        Test.Check("later import without the chats: labels", "Deleted; Deleted; ", Marks(without, Chats));
        Test.Check("later import without the chats: no undo", false, Chats.Any(without.CanUndoMark));
        Test.Check("later import without the chats: totals", "1 of 3, 2 marked",
            $"{without.Counts.Total} of {without.Size}, {without.MarkedCount} marked");
        without.CheckAllShown();
        Test.Check("later import without the chats: only the imported one can be checked", "3", Titles(without.CheckedShown));
        without.SetMarks(DeletedMarks.None);
        Test.Check("later import without the chats: no copy without a mark", "3; 1", $"{Titles(without.Shown)}; {without.Size}");

        string Marks(ChatList list, IEnumerable<Conversation> chats) =>
            string.Join("; ", chats.Select(c => Labels.Mark(list.StateOf(c))));
    }

    private static void CopyFileChecks()
    {
        var files = new Files();
        Test.Check("copies: none yet", 0, files.Copies.Load().Count);
        Test.Check("copies: loading creates no file", false, File.Exists(files.CopyPath));
        files.Copies.Save([Chats[0], Chats[1]]);
        files.Copies.Save([Chats[0] with { Title = "newer" }]);
        Test.Check("copies: a newer copy takes the place of the old one", "2,newer",
            string.Join(",", files.Copies.Load().Select(c => c.Title).Order()));

        File.WriteAllText(files.CopyPath, "not a database, but long enough to look like a damaged one");
        Test.Check("copies: damaged", nameof(InvalidDataException), Thrown(() => files.Copies.Load()));
        Test.Check("copies: the damaged file is kept", true, File.Exists(files.CopyPath + ".damaged"));
        files.Copies.Save([Chats[2]]);
        Test.Check("copies: usable again", "3", Titles(files.Copies.Load()));
    }

    private static void SettingChecks()
    {
        DeletionResult[] results = [new(Chats[0], DeletionOutcome.NotStarted, "", true), new(Chats[1], DeletionOutcome.Deleted, "", false),
            new(Chats[2], DeletionOutcome.Deleted, "", false)];
        Test.Check("result text", "Deleted: 2   Not started: 1", Labels.Results(results));

        var path = Path.Combine(_folder, "new", "settings.json");
        Test.Check("setting: default", 5, BulkDeleteSettings.Load(path).MaximumPerRun);
        new BulkDeleteSettings(50, 45).Save(path);
        Test.Check("setting: remembered", new BulkDeleteSettings(50, 45), BulkDeleteSettings.Load(path));
        Test.Check("setting: the pause is used", TimeSpan.FromSeconds(45), BulkDeleteTiming.For(BulkDeleteSettings.Load(path)).Pause);
        foreach (var wrong in new[] { 2, 601 })
        {
            Test.Check($"setting: a pause of {wrong} is refused", nameof(InvalidOperationException),
                Thrown(() => new BulkDeleteSettings(5, wrong).Save(path)));
        }

        File.WriteAllText(path, """{"MaximumPerRun":50}""");
        Test.Check("setting: a file without the pause", new BulkDeleteSettings(50, 30), BulkDeleteSettings.Load(path));
        foreach (var wrong in new[] { 0, -1, 501 })
        {
            Test.Check($"setting: {wrong} is refused", nameof(InvalidOperationException), Thrown(() => new BulkDeleteSettings(wrong).Save(path)));
        }

        foreach (var damage in new[] { "", "null", "{}", "[]", """{"MaximumPerRun":9999}""", """{"MaximumPerRun":"many"}""" })
        {
            File.WriteAllText(path, damage);
            Test.Check($"setting: '{damage}' gives the default", 5, BulkDeleteSettings.Load(path).MaximumPerRun);
        }
    }

    /// <summary>Everything about chats goes, and nothing else (D39).</summary>
    private static void ClearChecks()
    {
        var root = Path.Combine(_folder, "clear");
        var data = Path.Combine(root, "Database");
        Test.Check("clear: no folder yet", null, Thrown(() => LocalData.Clear(data)));
        Directory.CreateDirectory(data);

        var marks = new MarkStore(Path.Combine(data, LocalData.Marks));
        var settings = Path.Combine(root, "settings.json");
        void Fill()
        {
            marks.Update(m => m.WithVerified(Chats[0].Id, Import));
            new DeletedCopyStore(Path.Combine(data, LocalData.Copies)).Save(Chats);
            new SnapshotStore(Path.Combine(data, LocalData.Chats)).Save(new Snapshot(new ImportedExport(Chats, 0, ["a.json"], []), Import));
            foreach (var name in new[] { "deleted-chats.db.damaged2", "sessions.db.new", "sessions.db-journal", "sessions.dbx", "notes.txt" })
            {
                File.WriteAllText(Path.Combine(data, name), "text");
            }

            new BulkDeleteSettings(7).Save(settings);
        }

        string Left() => string.Join(",", Directory.GetFiles(data).Select(Path.GetFileName).Order(StringComparer.Ordinal));

        Fill();
        using (DeletionLog.TryOpen(Path.Combine(data, LocalData.Log)))
        {
            var before = Left();
            Test.Check("clear: refused during a run", nameof(IOException), Thrown(() => LocalData.Clear(data)));
            Test.Check("clear: nothing is gone after that", before, Left());
        }

        LocalData.Clear(data);
        Test.Check("clear: only other files are left", "notes.txt,sessions.dbx", Left());
        Test.Check("clear: the settings stay", 7, BulkDeleteSettings.Load(settings).MaximumPerRun);
        Test.Check("clear: no marks", 0, marks.Load().Imports.Count);

        // The same export again, as if nothing was ever deleted.
        Test.Check("clear: a deleted chat is an ordinary one after a new import", "1,2,3",
            Titles(new ChatList(Chats, Import, TimeZoneInfo.Utc, marks.Load(), []).Review(Chats).Candidates));
    }

    private static IReadOnlyList<DeletionResult> Go(FakeSite site, IDeletionRecords records, CancellationToken stop = default) =>
        new BulkDeleteRun(site, records, Fast).RunAsync(Chats, 3, null, stop).GetAwaiter().GetResult();

    private static Conversation Chat(int number) => new()
    {
        Id = $"00000000-0000-0000-0000-00000000000{number}",
        Title = $"{number}",
        Membership = Membership.InferredStandalone,
        Archived = false,
        LastMessage = Import.AddYears(number - 5),
        Transcript = "Text"
    };

    private static int Number(string id) => id[^1] - '0';

    private static string Outcomes(IEnumerable<DeletionResult> results) => string.Join(",", results.Select(r => r.Outcome));

    private static string Marked(IEnumerable<DeletionResult> results) =>
        string.Join(",", results.Where(r => r.Outcome == DeletionOutcome.Deleted).Select(r => Number(r.Chat.Id)));

    private static string Titles(IEnumerable<Conversation> chats) => string.Join(",", chats.Select(c => c.Title));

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

    private sealed class Direct(Action<DeletionProgress> report) : IProgress<DeletionProgress>
    {
        public void Report(DeletionProgress value) => report(value);
    }

    private sealed class Files
    {
        private readonly string _path = Path.Combine(_folder, Guid.NewGuid().ToString());

        public Files()
        {
            Marks = new MarkStore(Path.Combine(_path, "marks.json"));
            Copies = new DeletedCopyStore(CopyPath);
        }

        public string Log => Path.Combine(_path, "deletion-log.jsonl");

        public string CopyPath => Path.Combine(_path, "copies.db");

        public MarkStore Marks { get; }

        public DeletedCopyStore Copies { get; }
    }

    private sealed class FakeRecords : IDeletionRecords
    {
        public List<int> Marked { get; } = [];

        public List<int> Copied { get; } = [];

        public int NotCandidate { get; init; }

        public Action<int, string> Before { get; init; } = (_, _) => { };

        public bool IsCandidate(Conversation chat)
        {
            Before(Number(chat.Id), "candidate");
            return Number(chat.Id) != NotCandidate;
        }

        public void KeepCopy(Conversation chat)
        {
            Before(Number(chat.Id), "copy");
            Copied.Add(Number(chat.Id));
        }

        public void LogAboutToDelete(Conversation chat) => Before(Number(chat.Id), "about");

        public void LogResult(DeletionResult result) => Before(Number(result.Chat.Id), "result");

        public void MarkDeleted(Conversation chat)
        {
            Before(Number(chat.Id), "mark");
            Marked.Add(Number(chat.Id));
        }
    }

    /// <summary>Behaves like a site with three chats. A test can change what happens at one step of one chat.</summary>
    private sealed class FakeSite : IDeletionSite
    {
        private int _chat;

        public Dictionary<(int Chat, string Step), SiteAnswer> Answers { get; } = [];

        public (int Chat, string Address) Shows { get; set; }

        public (int Chat, ProjectSign Sign) Project { get; set; }

        public (int Chat, string Step) Hangs { get; set; }

        public (int Chat, string Step) Throws { get; set; }

        public int LeavesAfterPrepare { get; set; }

        /// <summary>How often a deleted chat is still shown.</summary>
        public (int Chat, int Times) StaysFor { get; set; }

        public bool IgnoresCancel { get; init; }

        public Action<int, string> Before { get; init; } = (_, _) => { };

        public List<int> Deleted { get; } = [];

        public List<int> Opened { get; } = [];

        public int Steps { get; private set; }

        public string? Address { get; private set; }

        public async Task<SiteAnswer> OpenChatAsync(Uri address, CancellationToken cancel)
        {
            _chat = Number(address.AbsoluteUri);
            Opened.Add(_chat);
            Address = Shows.Chat == _chat ? Shows.Address : address.AbsoluteUri;
            return await StepAsync("open", SiteAnswer.Ok, cancel);
        }

        public async Task<SiteAnswer> CheckDeletedAsync(Uri address, CancellationToken cancel)
        {
            _chat = Number(address.AbsoluteUri);
            Opened.Add(_chat);
            if (StaysFor.Chat == _chat && StaysFor.Times > 0)
            {
                StaysFor = (_chat, StaysFor.Times - 1);
                return await StepAsync("reopen", SiteAnswer.Ok, cancel);
            }

            Address = SiteUrls.Home.AbsoluteUri;
            return await StepAsync("reopen", SiteAnswer.ChatUnavailable, cancel);
        }

        public async Task<ProjectSign> FindProjectAsync(CancellationToken cancel)
        {
            await StepAsync("project", SiteAnswer.Ok, cancel);
            return Project.Chat == _chat ? Project.Sign : ProjectSign.NotInProject;
        }

        public Task<SiteAnswer> OpenDeleteWindowAsync(CancellationToken cancel) => StepAsync("menu", SiteAnswer.Ok, cancel);

        public async Task<SiteAnswer> PrepareConfirmationAsync(CancellationToken cancel)
        {
            var answer = await StepAsync("prepare", SiteAnswer.Ok, cancel);
            if (LeavesAfterPrepare == _chat)
            {
                Address = SiteUrls.Home.AbsoluteUri;
            }

            return answer;
        }

        public async Task<SiteAnswer> ConfirmAsync(CancellationToken cancel)
        {
            var answer = await StepAsync("confirm", SiteAnswer.Ok, cancel);
            if (answer == SiteAnswer.Ok)
            {
                Deleted.Add(_chat);
            }

            return answer;
        }

        private async Task<SiteAnswer> StepAsync(string step, SiteAnswer normal, CancellationToken cancel)
        {
            Steps++;
            Before(_chat, step);
            await Task.Yield();
            if (Throws == (_chat, step))
            {
                throw new InvalidOperationException("boom");
            }

            if (Hangs == (_chat, step))
            {
                await Task.Delay(IgnoresCancel ? TimeSpan.FromMilliseconds(600) : Timeout.InfiniteTimeSpan,
                    IgnoresCancel ? CancellationToken.None : cancel);
            }

            return Answers.GetValueOrDefault((_chat, step), normal);
        }
    }
}
