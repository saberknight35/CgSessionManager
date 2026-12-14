namespace SessionManager.Core;

/// <summary>Totals for the whole export, whatever the filters are. Archived chats are also in one of the other groups.</summary>
/// <param name="Archived">Only chats that the export says are archived (D3).</param>
public sealed record ChatCounts(int Total, int Project, int Standalone, int Unknown, int Archived)
{
    public static ChatCounts Of(IReadOnlyCollection<Conversation> chats) => new(
        chats.Count,
        chats.Count(c => c.Membership == Membership.InferredProject),
        chats.Count(c => c.Membership == Membership.InferredStandalone),
        chats.Count(c => c.Membership == Membership.Unknown),
        chats.Count(c => c.Archived == true));
}
