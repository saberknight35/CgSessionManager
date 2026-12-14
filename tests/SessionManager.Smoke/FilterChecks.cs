using SessionManager.Core;

namespace SessionManager.Smoke;

/// <summary>Counts, filters and sorting of the chat list.</summary>
internal static class FilterChecks
{
    private static readonly TimeZoneInfo Jakarta = Zone(7);

    public static void Run(string samplePath)
    {
        SampleList(samplePath);
        TitleAndStatus();
        Dates();
    }

    private static void SampleList(string path)
    {
        var chats = ExportImporter.Read(path).Conversations;
        Test.Check("counts: sample", new ChatCounts(5, 1, 3, 1, 0), ChatCounts.Of(chats));
        Test.Check("counts: nothing", new ChatCounts(0, 0, 0, 0, 0), ChatCounts.Of([]));

        void Shows(string name, ChatFilter filter, string titles) =>
            Test.Check($"filter: sample, {name}", titles,
                string.Join(", ", filter.Apply(chats, TimeZoneInfo.Utc).Select(c => c.Title)));

        Shows("default", new(), "Old chat, New chat, Unknown date");
        Shows("newest first", new() { NewestFirst = true }, "New chat, Old chat, Unknown date");
        Shows("project", new() { Membership = Membership.InferredProject }, "Project chat");
        Shows("unknown membership", new() { Membership = Membership.Unknown }, "Unknown membership");
        Shows("everything", new() { Membership = null },
            "Old chat, Project chat, Unknown membership, New chat, Unknown date");
        Shows("title and date", new() { Membership = null, Title = "chat", LastMessageBefore = new(2024, 1, 1) },
            "Old chat, Project chat");
    }

    private static void TitleAndStatus()
    {
        Conversation[] chats =
        [
            Chat("Resep NASI goreng", archived: false), Chat("nasi uduk", archived: true), Chat("Mie", archived: null), Chat(null)
        ];
        Test.Check("counts: archived", new ChatCounts(4, 0, 4, 0, 1), ChatCounts.Of(chats));

        void Shows(string name, ChatFilter filter, string titles) =>
            Test.Check($"filter: {name}", titles,
                string.Join(", ", filter.Apply(chats, TimeZoneInfo.Utc).Select(c => c.Title ?? "-")));

        var all = new ChatFilter { Archived = ArchivedFilter.ShowAll };
        Shows("archived hidden, unknown shown", new(), "Resep NASI goreng, Mie, -");
        Shows("archived shown too", all, "Resep NASI goreng, nasi uduk, Mie, -");
        Shows("only archived", new() { Archived = ArchivedFilter.OnlyArchived }, "nasi uduk");
        Shows("title in any letter case", all with { Title = " Nasi " }, "Resep NASI goreng, nasi uduk");
        Shows("blank title", all with { Title = "  " }, "Resep NASI goreng, nasi uduk, Mie, -");
        Shows("title not found", all with { Title = "nasi*" }, "");

        // Escaped, because the two forms of a letter and the kinds of space look the same here.
        void Finds(string name, string title, string search, bool expected = true) =>
            Test.Check($"search: {name}", expected,
                new ChatFilter { Title = search }.Apply([Chat(title)], TimeZoneInfo.Utc).Count == 1);

        Finds("accent as two characters in the title", "Cafe\u0301 list", "CAF\u00c9");
        Finds("accent as two characters in the search", "Caf\u00e9 list", "cafe\u0301");
        Finds("no accent in the search", "Cafe\u0301 list", "cafe", expected: false);
        Finds("no-break space in the title", "Trip\u00a0plan", "trip plan");
        Finds("narrow space in the title", "Trip\u202fplan", "trip plan");
        Finds("no-break space in the search", "Trip plan", "\u00a0trip\u00a0plan");
        Finds("characters that are not valid", "Trip \ud800", "trip");
        Finds("characters that are not valid in the search", "Trip \ud800", "\ud800");
    }

    private static void Dates()
    {
        // Midnight on 1 March in Jakarta is 17:00 UTC on 28 February.
        var midnight = new DateTimeOffset(2025, 2, 28, 17, 0, 0, TimeSpan.Zero);
        Conversation[] chats =
        [
            Chat("undated"), Chat("at midnight", midnight), Chat("just before", midnight.AddMilliseconds(-1)),
            Chat("same time", midnight)
        ];

        void Shows(string name, ChatFilter filter, TimeZoneInfo zone, string titles) =>
            Test.Check($"filter: {name}", titles, string.Join(", ", filter.Apply(chats, zone).Select(c => c.Title)));

        var before = new ChatFilter { LastMessageBefore = new(2025, 3, 1) };
        Shows("the chosen day is not included", before, Jakarta, "just before, undated");
        Shows("the day depends on the time zone", before, TimeZoneInfo.Utc, "just before, at midnight, same time, undated");
        Shows("before and newest first", before with { NewestFirst = true }, TimeZoneInfo.Utc,
            "at midnight, same time, just before, undated");
        Shows("equal dates keep their order", new(), Jakarta, "just before, at midnight, same time, undated");

        chats = [Chat("last", DateTimeOffset.MaxValue), Chat("first", DateTimeOffset.MinValue)];
        Shows("extreme dates, east", before, Zone(14), "first");
        Shows("extreme dates, west", before, Zone(-12), "first");

        // Midnight on 1 July in New York is 04:00 UTC, because of daylight saving time.
        var summer = new DateTimeOffset(2025, 7, 1, 4, 0, 0, TimeSpan.Zero);
        chats = [Chat("at midnight", summer), Chat("just before", summer.AddMilliseconds(-1))];
        Shows("daylight saving time", new() { LastMessageBefore = new(2025, 7, 1) },
            TimeZoneInfo.FindSystemTimeZoneById("America/New_York"), "just before");
    }

    private static Conversation Chat(string? title, DateTimeOffset? last = null, bool? archived = false) =>
        new() { Id = title ?? "-", Title = title, Membership = Membership.InferredStandalone, LastMessage = last, Archived = archived };

    private static TimeZoneInfo Zone(int hours) =>
        TimeZoneInfo.CreateCustomTimeZone($"UTC{hours}", TimeSpan.FromHours(hours), null, null);
}
