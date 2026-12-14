using SessionManager.Core;

namespace SessionManager.Smoke;

/// <summary>Which chats may be reviewed for deletion.</summary>
internal static class ReviewChecks
{
    private static readonly Conversation Candidate = new()
    {
        Id = "11111111-2222-3333-4444-555555555555",
        Membership = Membership.InferredStandalone,
        Archived = false,
        LastMessage = DateTimeOffset.UnixEpoch // An impossible date is not an unknown date (D14).
    };

    public static void Run(string samplePath)
    {
        var sample = DeletionReview.Of(new ChatFilter { Membership = null }.Apply(
            ExportImporter.Read(samplePath).Conversations, TimeZoneInfo.Utc));
        Test.Check("review: sample candidates", "Old chat, New chat", string.Join(", ", sample.Candidates.Select(c => c.Title)));
        Test.Check("review: sample exclusions",
            "Project chat: InProject; Unknown membership: UnknownMembership, UnknownArchived; Unknown date: UnknownDate",
            string.Join("; ", sample.Excluded.Select(e => $"{e.Chat.Title}: {string.Join(", ", e.Reasons)}")));

        void Gives(string name, Conversation chat, params ExclusionReason[] reasons)
        {
            var review = DeletionReview.Of([chat]);
            Test.Check($"review: {name}, candidates", reasons.Length == 0 ? 1 : 0, review.Candidates.Count);
            Test.Check($"review: {name}, reasons", string.Join(",", reasons),
                string.Join(",", review.Excluded.SelectMany(e => e.Reasons)));
        }

        Gives("candidate", Candidate);
        Gives("project", Candidate with { Membership = Membership.InferredProject }, ExclusionReason.InProject);
        Gives("unknown membership", Candidate with { Membership = Membership.Unknown }, ExclusionReason.UnknownMembership);
        Gives("unfamiliar membership", Candidate with { Membership = (Membership)99 }, ExclusionReason.UnknownMembership);
        Gives("archived", Candidate with { Archived = true }, ExclusionReason.Archived);
        Gives("unknown archived", Candidate with { Archived = null }, ExclusionReason.UnknownArchived);
        Gives("only an update time", Candidate with { LastMessage = null, Updated = DateTimeOffset.UnixEpoch },
            ExclusionReason.UnknownDate);
        Gives("no valid link", Candidate with { Id = "abc" }, ExclusionReason.NoValidLink);
        // It would open the same address as the chat with this ID in small letters, which may be a project chat.
        Gives("ID in capitals", Candidate with { Id = "AAAAAAAA-2222-3333-4444-555555555555" }, ExclusionReason.NoValidLink);
        Gives("nothing known", new Conversation { Id = "x" }, ExclusionReason.UnknownMembership,
            ExclusionReason.UnknownArchived, ExclusionReason.UnknownDate, ExclusionReason.NoValidLink);
        Test.Check("review: nothing selected", 0, DeletionReview.Of([]).Candidates.Count);
    }
}
