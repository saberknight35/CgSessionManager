namespace SessionManager.Core;

/// <summary>
/// The imported chats with the current filter and check marks. Check marks survive filter changes, but actions only use
/// the chats that are both checked and shown.
/// </summary>
/// <param name="chats">Chats with unique IDs.</param>
/// <param name="zone">The time zone for the date filter. The app uses the one of Windows.</param>
public sealed class ChatList(IReadOnlyList<Conversation> chats, TimeZoneInfo zone)
{
    private readonly HashSet<string> _checked = [];

    public ChatFilter Filter { get; private set; } = new();

    /// <summary>The chats that pass the filter, in the order of the list.</summary>
    public IReadOnlyList<Conversation> Shown { get; private set; } = new ChatFilter().Apply(chats, zone);

    /// <summary>Totals for the whole export, whatever the filter is.</summary>
    public ChatCounts Counts { get; } = ChatCounts.Of(chats);

    /// <summary>The only chats that actions may use.</summary>
    public IReadOnlyList<Conversation> CheckedShown => [.. Shown.Where(IsChecked)];

    public int HiddenChecked => _checked.Count - CheckedShown.Count;

    public void Apply(ChatFilter filter)
    {
        Filter = filter;
        Shown = filter.Apply(chats, zone);
    }

    public bool IsChecked(Conversation chat) => _checked.Contains(chat.Id);

    public void SetChecked(Conversation chat, bool value)
    {
        if (value)
        {
            _checked.Add(chat.Id);
        }
        else
        {
            _checked.Remove(chat.Id);
        }
    }

    /// <summary>Takes over the check marks of chats that are also in an earlier import (D24).</summary>
    public void KeepChecks(ChatList earlier) => _checked.UnionWith(chats.Where(earlier.IsChecked).Select(c => c.Id));

    public void CheckAllShown() => _checked.UnionWith(Shown.Select(c => c.Id));

    /// <summary>Also clears the check marks of chats that the filter hides.</summary>
    public void ClearChecks() => _checked.Clear();
}
