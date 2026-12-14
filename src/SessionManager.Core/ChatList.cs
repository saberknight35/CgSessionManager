namespace SessionManager.Core;

/// <summary>
/// The imported chats with the current filter, check marks and "I deleted this" marks. Check marks survive filter changes,
/// but actions only use the chats that are both checked and shown.
/// </summary>
public sealed class ChatList
{
    private readonly IReadOnlyList<Conversation> _chats;
    private readonly DateTimeOffset _importedAt;
    private readonly TimeZoneInfo _zone;
    private readonly HashSet<string> _checked = [];
    private DeletedMarks _marks;

    /// <param name="chats">Chats with unique IDs.</param>
    /// <param name="importedAt">The time of this import, which decides what a mark means (D9).</param>
    /// <param name="zone">The time zone for the date filter. The app uses the one of Windows.</param>
    public ChatList(IReadOnlyList<Conversation> chats, DateTimeOffset importedAt, TimeZoneInfo zone, DeletedMarks marks)
    {
        _chats = chats;
        _importedAt = importedAt;
        _zone = zone;
        _marks = marks;
        Counts = ChatCounts.Of(chats);
        Shown = Filtered();
    }

    public ChatFilter Filter { get; private set; } = new();

    /// <summary>True to show only the chats marked as deleted, false to show only the others (D27).</summary>
    public bool ShowsMarked { get; private set; }

    /// <summary>The chats that pass the filter, in the order of the list.</summary>
    public IReadOnlyList<Conversation> Shown { get; private set; }

    /// <summary>Totals for the whole export, whatever the filter and the marks are.</summary>
    public ChatCounts Counts { get; }

    /// <summary>How many chats are marked as deleted. Chats that came back with a later import are not counted.</summary>
    public int MarkedCount => _chats.Count(c => StateOf(c) == MarkState.Deleted);

    /// <summary>The only chats that actions may use.</summary>
    public IReadOnlyList<Conversation> CheckedShown => [.. Shown.Where(IsChecked)];

    public int HiddenChecked => _checked.Count - CheckedShown.Count;

    public void Apply(ChatFilter filter, bool showMarked = false)
    {
        Filter = filter;
        ShowsMarked = showMarked;
        Shown = Filtered();
    }

    public MarkState StateOf(Conversation chat) => _marks.StateOf(chat.Id, _importedAt);

    /// <summary>These marks and one more, for this import. They are only used after <see cref="SetMarks"/>.</summary>
    public DeletedMarks Mark(DeletedMarks marks, Conversation chat) => marks.With(chat.Id, _importedAt);

    /// <summary>A chat that is now marked as deleted loses its check mark, because there is nothing left to do with it.</summary>
    public void SetMarks(DeletedMarks marks)
    {
        var old = _marks;
        _marks = marks;
        _checked.RemoveWhere(id => marks.StateOf(id, _importedAt) == MarkState.Deleted
            && old.StateOf(id, _importedAt) != MarkState.Deleted);
        Shown = Filtered();
    }

    /// <summary>Reviews these chats for deletion, without those that are marked as deleted by now (D26).</summary>
    public DeletionReview Review(IEnumerable<Conversation> chats) =>
        DeletionReview.Of(chats.Where(c => StateOf(c) != MarkState.Deleted));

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
    public void KeepChecks(ChatList earlier) => _checked.UnionWith(_chats.Where(earlier.IsChecked).Select(c => c.Id));

    public void CheckAllShown() => _checked.UnionWith(Shown.Select(c => c.Id));

    /// <summary>Also clears the check marks of chats that the filter hides.</summary>
    public void ClearChecks() => _checked.Clear();

    private List<Conversation> Filtered() =>
        Filter.Apply(_chats.Where(c => StateOf(c) == MarkState.Deleted == ShowsMarked), _zone);
}
