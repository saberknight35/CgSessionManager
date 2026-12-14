namespace SessionManager.Core;

/// <summary>Where a chat seems to belong. Always inferred from the export, never confirmed by the site.</summary>
public enum Membership
{
    Unknown,
    InferredStandalone,
    InferredProject
}

/// <summary>One chat from an export. Null means the export does not say, and must stay unknown.</summary>
public sealed record Conversation
{
    public required string Id { get; init; }

    public string? Title { get; init; }

    public Membership Membership { get; init; }

    public string? ProjectId { get; init; }

    public DateTimeOffset? Created { get; init; }

    public DateTimeOffset? Updated { get; init; }

    /// <summary>Latest visible user or assistant message on the active branch. Not the same as <see cref="Updated"/>.</summary>
    public DateTimeOffset? LastMessage { get; init; }

    public bool? Archived { get; init; }

    /// <summary>Visible messages on the active branch. The website may count differently.</summary>
    public int MessageCount { get; init; }

    /// <summary>The active branch as plain text.</summary>
    public string Transcript { get; init; } = "";

    /// <summary>False if part of the active branch is missing or damaged, so the transcript may be partial.</summary>
    public bool BranchComplete { get; init; }
}
