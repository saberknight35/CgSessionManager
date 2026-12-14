using SessionManager.Core;

namespace SessionManager.Smoke;

/// <summary>Check marks on the chat list, and the texts about an import.</summary>
internal static class ListChecks
{
    public static void Run(string samplePath)
    {
        var chats = ExportImporter.Read(samplePath).Conversations;
        var list = new ChatList(chats, DateTimeOffset.UnixEpoch, TimeZoneInfo.Utc, DeletedMarks.None);

        void Has(string name, string shown, string checkedShown, string text)
        {
            Test.Check($"list: {name}, shown", shown, Titles(list.Shown));
            Test.Check($"list: {name}, checked and shown", checkedShown, Titles(list.CheckedShown));
            Test.Check($"list: {name}, text", text, Labels.Checked(list));
        }

        const string all = "Old chat, New chat, Unknown date";
        Has("start", all, "", "0 checked");

        // In the opposite order, to show that actions follow the list.
        list.SetChecked(Chat("New chat"), true);
        list.SetChecked(Chat("Old chat"), true);
        list.SetChecked(Chat("Old chat"), true);
        Has("two checked", all, "Old chat, New chat", "2 checked");

        const string oneHidden = "1 checked, and 1 more hidden by the filters. Hidden chats are left out of the actions.";
        list.Apply(list.Filter with { Title = "old" });
        Has("one hidden", "Old chat", "Old chat", oneHidden);
        Test.Check("list: counts ignore the filter", new ChatCounts(5, 1, 3, 1, 0), list.Counts);

        list.SetChecked(Chat("Old chat"), false);
        Has("unchecked", "Old chat", "",
            "0 checked, and 1 more hidden by the filters. Hidden chats are left out of the actions.");

        list.CheckAllShown();
        Has("all shown checked", "Old chat", "Old chat", oneHidden);

        list.Apply(new ChatFilter());
        Has("check marks come back", all, "Old chat, New chat", "2 checked");

        list.Apply(list.Filter with { Title = "old" });
        list.ClearChecks();
        list.Apply(new ChatFilter());
        Has("hidden ones are cleared too", all, "", "0 checked");

        // A chat that was checked but is no longer in the new export was probably deleted on the site.
        list.CheckAllShown();
        var newer = new ChatList([Chat("Project chat"), Chat("Old chat"), new Conversation { Id = "new" }],
            DateTimeOffset.UnixEpoch.AddDays(1), TimeZoneInfo.Utc, DeletedMarks.None);
        newer.KeepChecks(list);
        Test.Check("list: check marks after a new import", "Old chat", Titles(newer.CheckedShown));
        Test.Check("list: no check marks for chats that are gone", 0, newer.HiddenChecked);

        void Imported(string name, int skipped, string[] files, string[] missing, string result, string? warning)
        {
            var export = new ImportedExport(files.Length == 1 ? chats : [chats[0]], skipped, files, missing);
            var snapshot = new Snapshot(export, new DateTimeOffset(2026, 12, 14, 13, 30, 0, TimeSpan.Zero));
            Test.Check($"import text: {name}", result, Labels.ImportResult(snapshot, TimeZoneInfo.Utc));
            Test.Check($"import text: {name}, warning", warning, Labels.MissingParts(export));
        }

        Imported("one file", 0, ["a"], [], "Imported on 2026-12-14 13:30: 5 chats from 1 file.", null);
        Imported("one skipped", 1, ["a", "b"], ["1"],
            "Imported on 2026-12-14 13:30: 1 chat from 2 files. 1 record could not be read and was skipped.",
            "This list is incomplete: part 1 of the export is missing.");
        Imported("several skipped", 2, ["a"], ["1-2"],
            "Imported on 2026-12-14 13:30: 5 chats from 1 file. 2 records could not be read and were skipped.",
            "This list is incomplete: parts 1-2 of the export are missing.");
        Imported("two gaps", 0, ["a"], ["1", "3-4"], "Imported on 2026-12-14 13:30: 5 chats from 1 file.",
            "This list is incomplete: parts 1, 3-4 of the export are missing.");

        Test.Check("label: untitled", "(untitled)", Labels.Title(new Conversation { Id = "x" }));
        Test.Check("label: title on one line", "a  b c d", Labels.Title(new Conversation { Id = "x", Title = "a\r\nb\tc\u2028d" }));
        foreach (var reason in Enum.GetValues<ExclusionReason>())
        {
            Test.Check($"label: {reason} has a text", true, Labels.Reason(reason) != Labels.Unknown);
        }

        Conversation Chat(string title) => chats.Single(c => c.Title == title);
    }

    private static string Titles(IEnumerable<Conversation> chats) => string.Join(", ", chats.Select(c => c.Title));
}
