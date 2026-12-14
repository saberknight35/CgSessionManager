using System.Collections.Immutable;

namespace SessionManager.Core;

public enum MarkState
{
    None,

    /// <summary>The user says the chat was deleted on the official site, so the list hides it (D8).</summary>
    Deleted,

    /// <summary>The chat was marked, but a later import still contains it. It is shown with a label (D9).</summary>
    StillInExport
}

/// <summary>
/// The chats that the user marked with "I deleted this". Only local: a mark never changes the account, and it is the user's
/// word, not something the app can check.
/// </summary>
/// <param name="Imports">
/// For every marked chat ID, the time of the import that was on screen when the user marked it. A mark hides the chat only
/// in that import. Comparing imports instead of clock times keeps this right if the clock of the computer is changed.
/// </param>
public sealed record DeletedMarks(ImmutableDictionary<string, DateTimeOffset> Imports)
{
    public static DeletedMarks None { get; } = new(ImmutableDictionary.Create<string, DateTimeOffset>(StringComparer.Ordinal));

    public DeletedMarks With(string chatId, DateTimeOffset importedAt) => new(Imports.SetItem(chatId, importedAt));

    public DeletedMarks Without(string chatId) => new(Imports.Remove(chatId));

    /// <param name="importedAt">The time of the import that is on screen.</param>
    public MarkState StateOf(string chatId, DateTimeOffset importedAt) =>
        !Imports.TryGetValue(chatId, out var markedIn) ? MarkState.None
        : markedIn == importedAt ? MarkState.Deleted
        : MarkState.StillInExport;
}
