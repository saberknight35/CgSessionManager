namespace SessionManager.Core;

/// <summary>Which chats the list shows, by their mark. A chat that came back with a later import (D9) is not "marked".</summary>
public enum MarkedFilter
{
    ShowAll,
    HideMarked,
    OnlyMarked
}

/// <summary>
/// The imported chats with the current filter, check marks and marks as deleted. Check marks survive filter changes,
/// but actions only use the chats that are both checked and shown.
/// </summary>
public sealed class ChatList
{
    private readonly HashSet<string> _imported;
    private readonly DateTimeOffset _importedAt;
    private readonly TimeZoneInfo _zone;
    private readonly HashSet<string> _checked = [];
    private DeletedMarks _marks;

    /// <param name="chats">The imported chats, with unique IDs.</param>
    /// <param name="importedAt">The time of this import, which decides what a mark means (D9).</param>
    /// <param name="zone">The time zone for the date filter. The app uses the one of Windows.</param>
    /// <param name="kept">Copies of deleted chats. Those that this import does not contain are listed too (D36).</param>
    public ChatList(IReadOnlyList<Conversation> chats, DateTimeOffset importedAt, TimeZoneInfo zone, DeletedMarks marks,
        IReadOnlyList<Conversation>? kept = null)
    {
        _imported = chats.Select(c => c.Id).ToHashSet();
        _importedAt = importedAt;
        _zone = zone;
        _marks = marks;
        All = [.. chats, .. (kept ?? []).Where(c => !_imported.Contains(c.Id))];
        Counts = ChatCounts.Of(chats);
        Shown = Filtered();
    }

    public ChatFilter Filter { get; private set; } = new();

    public MarkedFilter Marked { get; private set; }

    /// <summary>The imported chats, and after them the kept copies of deleted chats.</summary>
    public IReadOnlyList<Conversation> All { get; }

    /// <summary>The chats that pass the filter, in the order of the list.</summary>
    public IReadOnlyList<Conversation> Shown { get; private set; }

    /// <summary>Totals for the whole export, whatever the filter and the marks are. Kept copies are not counted.</summary>
    public ChatCounts Counts { get; }

    /// <summary>How many chats the list shows without any filter, with the kept copies.</summary>
    public int Size => All.Count(IsListed);

    /// <summary>How many chats are marked as deleted. Chats that came back with a later import are not counted.</summary>
    public int MarkedCount => All.Count(c => StateOf(c) == MarkState.Deleted);

    /// <summary>The only chats that actions may use.</summary>
    public IReadOnlyList<Conversation> CheckedShown => [.. Shown.Where(IsChecked)];

    public int HiddenChecked => _checked.Count - CheckedShown.Count;

    public void Apply(ChatFilter filter, MarkedFilter marked = MarkedFilter.ShowAll)
    {
        Filter = filter;
        Marked = marked;
        Shown = Filtered();
    }

    public MarkState StateOf(Conversation chat) =>
        _imported.Contains(chat.Id) ? _marks.StateOf(chat.Id, _importedAt)
        : _marks.Imports.ContainsKey(chat.Id) ? MarkState.Deleted
        : MarkState.None;

    /// <summary>Only for a mark by the user on a chat of this import. A kept copy is only listed because of its mark.</summary>
    public bool CanUndoMark(Conversation chat) =>
        StateOf(chat) != MarkState.None && _imported.Contains(chat.Id) && !_marks.Verified.Contains(chat.Id);

    /// <summary>These marks and one more, for this import. They are only used after <see cref="SetMarks"/>.</summary>
    public DeletedMarks Mark(DeletedMarks marks, Conversation chat) => marks.With(chat.Id, _importedAt);

    /// <summary>A chat that is now marked as deleted loses its check mark, because there is nothing left to do with it.</summary>
    public void SetMarks(DeletedMarks marks)
    {
        _marks = marks;
        _checked.RemoveWhere(id => marks.StateOf(id, _importedAt) == MarkState.Deleted);
        Shown = Filtered();
    }

    /// <summary>Reviews these chats for deletion. Those that are marked as deleted by now are listed apart (D33).</summary>
    public DeletionReview Review(IReadOnlyList<Conversation> chats) =>
        DeletionReview.Of(chats.Where(CanCheck)) with { Deleted = [.. chats.Where(c => !CanCheck(c))] };

    public bool IsChecked(Conversation chat) => _checked.Contains(chat.Id);

    /// <summary>False for a deleted chat, because there is nothing left to do with it.</summary>
    public bool CanCheck(Conversation chat) => StateOf(chat) != MarkState.Deleted;

    public void SetChecked(Conversation chat, bool value)
    {
        if (value && CanCheck(chat))
        {
            _checked.Add(chat.Id);
        }
        else
        {
            _checked.Remove(chat.Id);
        }
    }

    /// <summary>Takes over the check marks of chats that are also in an earlier import (D24).</summary>
    public void KeepChecks(ChatList earlier) =>
        _checked.UnionWith(All.Where(c => earlier.IsChecked(c) && CanCheck(c)).Select(c => c.Id));

    public void CheckAllShown() => _checked.UnionWith(Shown.Where(CanCheck).Select(c => c.Id));

    /// <summary>Also clears the check marks of chats that the filter hides.</summary>
    public void ClearChecks() => _checked.Clear();

    private List<Conversation> Filtered() => Filter.Apply(All.Where(c => IsListed(c) && Marked switch
    {
        MarkedFilter.HideMarked => StateOf(c) != MarkState.Deleted,
        MarkedFilter.OnlyMarked => StateOf(c) == MarkState.Deleted,
        _ => true
    }), _zone);

    private bool IsListed(Conversation chat) => _imported.Contains(chat.Id) || StateOf(chat) == MarkState.Deleted;
}
