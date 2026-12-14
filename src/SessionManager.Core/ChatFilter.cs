using System.Text;

namespace SessionManager.Core;

/// <summary>Chats with an unknown archived status are in the first two, never in the last (D3, D18).</summary>
public enum ArchivedFilter
{
    HideArchived,
    ShowAll,
    OnlyArchived
}

/// <summary>What the chat list shows, and in which order. The default values are what the app starts with.</summary>
public sealed record ChatFilter
{
    /// <summary>Part of a title, in any letter case. Blank means every chat.</summary>
    public string Title { get; init; } = "";

    /// <summary>Null means every chat. Unknown chats are only shown by Unknown and by null.</summary>
    public Membership? Membership { get; init; } = Core.Membership.InferredStandalone;

    public ArchivedFilter Archived { get; init; }

    /// <summary>Only chats last used before this day. Chats with an unknown date stay in the list (D4).</summary>
    public DateOnly? LastMessageBefore { get; init; }

    public bool NewestFirst { get; init; }

    /// <summary>
    /// Filters and sorts by the last message. Unknown dates are last in both directions, and chats with equal dates keep
    /// their order.
    /// </summary>
    /// <param name="zone">The time zone that decides on which day a message was sent. The app uses the one of Windows.</param>
    public List<Conversation> Apply(IEnumerable<Conversation> chats, TimeZoneInfo zone)
    {
        var title = Searchable(Title).Trim();
        var shown = chats.Where(c => Matches(c, title, zone)).OrderBy(c => c.LastMessage is null);
        return [.. NewestFirst ? shown.ThenByDescending(c => c.LastMessage) : shown.ThenBy(c => c.LastMessage)];
    }

    private bool Matches(Conversation chat, string title, TimeZoneInfo zone) =>
        (title.Length == 0
            || (chat.Title is { } full && Searchable(full).Contains(title, StringComparison.OrdinalIgnoreCase)))
        && (Membership is null || chat.Membership == Membership)
        && Archived switch
        {
            ArchivedFilter.HideArchived => chat.Archived != true,
            ArchivedFilter.OnlyArchived => chat.Archived == true,
            _ => true
        }
        && (LastMessageBefore is null || chat.LastMessage is not { } last || Day(last, zone) < LastMessageBefore);

    /// <summary>
    /// The same form for text that looks the same: an accented letter can be one character or two, and there are several
    /// kinds of space.
    /// </summary>
    private static string Searchable(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormKC);
        }
        catch (ArgumentException)
        {
            // The text has characters that are not valid. It can still be compared as it is.
            return text;
        }
    }

    private static DateOnly Day(DateTimeOffset time, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, zone).DateTime);
}
