namespace SessionManager.Core;

/// <summary>Why a chat cannot be a deletion candidate.</summary>
public enum ExclusionReason
{
    InProject,
    UnknownMembership,
    Archived,
    UnknownArchived,
    UnknownDate,
    NoValidLink
}

/// <param name="Reasons">Every reason that applies, never empty.</param>
public sealed record ExcludedChat(Conversation Chat, IReadOnlyList<ExclusionReason> Reasons);

/// <summary>
/// Splits the selected chats into those the user may review for deletion and the rest with the reasons (D20).
/// It only makes a list. A chat's project status is inferred, so it must still be checked on the site.
/// </summary>
public sealed record DeletionReview(IReadOnlyList<Conversation> Candidates, IReadOnlyList<ExcludedChat> Excluded)
{
    /// <summary>Selected chats that are marked as deleted by now. They stay visible (D33), but are never candidates.</summary>
    public IReadOnlyList<Conversation> Deleted { get; init; } = [];

    /// <param name="selected">The chats that are both checked and visible, in the order of the list.</param>
    public static DeletionReview Of(IEnumerable<Conversation> selected)
    {
        var candidates = new List<Conversation>();
        var excluded = new List<ExcludedChat>();
        foreach (var chat in selected)
        {
            var reasons = Reasons(chat).ToList();
            if (reasons.Count == 0)
            {
                candidates.Add(chat);
            }
            else
            {
                excluded.Add(new ExcludedChat(chat, reasons));
            }
        }

        return new DeletionReview(candidates, excluded);
    }

    // Written as "anything but the one safe value", so that an unfamiliar value can never make a candidate.
    private static IEnumerable<ExclusionReason> Reasons(Conversation chat)
    {
        if (chat.Membership != Membership.InferredStandalone)
        {
            yield return chat.Membership == Membership.InferredProject
                ? ExclusionReason.InProject
                : ExclusionReason.UnknownMembership;
        }

        if (chat.Archived != false)
        {
            yield return chat.Archived == true ? ExclusionReason.Archived : ExclusionReason.UnknownArchived;
        }

        if (chat.LastMessage is null)
        {
            yield return ExclusionReason.UnknownDate;
        }

        if (SiteUrls.ForChat(chat.Id) is null)
        {
            yield return ExclusionReason.NoValidLink;
        }
    }
}
