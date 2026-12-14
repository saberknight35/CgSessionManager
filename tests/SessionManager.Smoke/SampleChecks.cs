using SessionManager.Core;

namespace SessionManager.Smoke;

/// <summary>The five synthetic records in samples/conversations.json.</summary>
internal static class SampleChecks
{
    public static void Run(string path)
    {
        using var file = File.OpenRead(path);
        var (chats, skipped) = ExportParser.Parse(file);

        Test.Check("sample: total", 5, chats.Count);
        Test.Check("sample: skipped", 0, skipped);
        Test.Check("sample: project", 1, chats.Count(c => c.Membership == Membership.InferredProject));
        Test.Check("sample: standalone", 3, chats.Count(c => c.Membership == Membership.InferredStandalone));
        Test.Check("sample: unknown", 1, chats.Count(c => c.Membership == Membership.Unknown));
        Test.Check("sample: archived", 0, chats.Count(c => c.Archived == true));

        var old = chats.Single(c => c.Title == "Old chat");
        Test.Check("sample: old chat ignores the replaced answer and the update time",
            DateTimeOffset.FromUnixTimeSeconds(1672567260), old.LastMessage);
        Test.Check("sample: created", DateTimeOffset.FromUnixTimeSeconds(1672567200), old.Created);
        Test.Check("sample: updated", DateTimeOffset.FromUnixTimeSeconds(1735725600), old.Updated);
        Test.Check("sample: old chat messages", 2, old.MessageCount);
        Test.Check("sample: old chat text",
            "You:\nHow do I sharpen a kitchen knife?\n\nChatGPT:\nUse a whetstone at a steady angle.", old.Transcript);

        var undated = chats.Single(c => c.Title == "Unknown date");
        Test.Check("sample: undated chat", null, undated.LastMessage);
        Test.Check("sample: undated chat has an update time", true, undated.Updated is not null);

        var unstated = chats.Single(c => c.Title == "Unknown membership");
        Test.Check("sample: archived not stated", null, unstated.Archived);
    }
}
