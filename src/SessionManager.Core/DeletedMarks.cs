using System.Collections.Immutable;

namespace SessionManager.Core;

public enum MarkState
{
    None,

    /// <summary>Deleted on the official site: the user says so (D8), or the app checked it (D35).</summary>
    Deleted,

    /// <summary>The chat was marked, but a later import still contains it. It is shown with a label (D9).</summary>
    StillInExport
}

/// <summary>
/// The chats that are marked as deleted. Only local: a mark never changes the account. A mark that the user made with
/// "I deleted this" is the user's word, while bulk delete marks a chat only after checking on the site.
/// </summary>
/// <param name="Imports">
/// For every marked chat ID, the time of the import that was on screen when it was marked. A mark by the user means
/// "deleted" only in that import. Comparing imports instead of clock times keeps this right if the clock of the computer is changed.
/// </param>
public sealed record DeletedMarks(ImmutableDictionary<string, DateTimeOffset> Imports)
{
    public static DeletedMarks None { get; } = new(ImmutableDictionary.Create<string, DateTimeOffset>(StringComparer.Ordinal));

    /// <summary>The marked chats whose deletion the app checked on the site. They stay deleted in every import (D35).</summary>
    public ImmutableHashSet<string> Verified { get; init; } = ImmutableHashSet.Create<string>(StringComparer.Ordinal);

    public DeletedMarks With(string chatId, DateTimeOffset importedAt) =>
        this with { Imports = Imports.SetItem(chatId, importedAt) };

    public DeletedMarks WithVerified(string chatId, DateTimeOffset importedAt) =>
        With(chatId, importedAt) with { Verified = Verified.Add(chatId) };

    /// <summary>Undoes a mark by the user. A deletion that the app checked cannot be undone.</summary>
    public DeletedMarks Without(string chatId) =>
        Verified.Contains(chatId) ? this : this with { Imports = Imports.Remove(chatId) };

    /// <param name="importedAt">The time of the import that is on screen.</param>
    public MarkState StateOf(string chatId, DateTimeOffset importedAt) =>
        !Imports.TryGetValue(chatId, out var markedIn) ? MarkState.None
        : markedIn == importedAt || Verified.Contains(chatId) ? MarkState.Deleted
        : MarkState.StillInExport;
}
