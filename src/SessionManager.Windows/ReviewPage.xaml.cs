using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>
/// Which of the checked chats qualify as deletion candidates, and why the others do not (D20). Chats that are marked as
/// deleted stay on this page, in red (D33).
/// </summary>
public partial class ReviewPage : UserControl, IChatPage
{
    private readonly ChatList _list;
    private readonly IReadOnlyList<Conversation> _chats;
    private readonly string _settingsPath = Path.Combine(AppFolder.Location, "bulk-delete-settings.json");

    /// <summary>The chats that the user checked for deletion. Always a part of the candidates.</summary>
    private readonly HashSet<string> _picked = new(StringComparer.Ordinal);

    private IReadOnlyList<Conversation> _candidates = [];

    /// <param name="chats">The chats that were checked and shown when the user asked for the review.</param>
    public ReviewPage(ChatList list, IReadOnlyList<Conversation> chats)
    {
        _list = list;
        _chats = chats;
        InitializeComponent();
        var settings = BulkDeleteSettings.Load(_settingsPath);
        MaximumBox.Text = settings.MaximumPerRun.ToString(CultureInfo.InvariantCulture);
        PauseBox.Text = settings.PauseSeconds.ToString(CultureInfo.InvariantCulture);
        Refresh();
    }

    public event Action? SelectedChatChanged;

    public event Action<Conversation>? OpenChatRequested;

    public event Action<Conversation>? MarkRequested;

    /// <summary>The user wants to delete these candidates with these settings. Not confirmed yet.</summary>
    public event Action<IReadOnlyList<Conversation>, BulkDeleteSettings>? DeleteRequested;

    /// <summary>The setting, or null if the box has no number that is allowed.</summary>
    private int? Maximum => Number(MaximumBox, BulkDeleteSettings.Smallest, BulkDeleteSettings.Largest);

    /// <inheritdoc cref="Maximum"/>
    private int? Pause => Number(PauseBox, BulkDeleteSettings.ShortestPause, BulkDeleteSettings.LongestPause);

    public Conversation? SelectedChat => ((Candidates.SelectedItem ?? Excluded.SelectedItem) as ReviewRow)?.Chat;

    /// <summary>Shows the review again after a chat was marked or a mark was undone.</summary>
    public void Refresh()
    {
        var review = _list.Review(_chats);
        var zone = TimeZoneInfo.Local;
        _candidates = review.Candidates;
        _picked.IntersectWith(_candidates.Select(c => c.Id));
        var open = _candidates.Select(c => c.Id).ToHashSet();
        var listed = review.Candidates.Concat(review.Deleted).ToHashSet();
        Fill(Candidates, _chats.Where(listed.Contains).Select(c => new CandidateRow(c, Labels.Title(c), Mark(c),
            Labels.Time(c.LastMessage, zone), Labels.Project(c.Membership), Labels.Messages(c), open.Contains(c.Id), this)));
        CandidatesText.Text = review.Candidates.Count == 0
            ? "None of the checked chats qualify."
            : $"Chats that qualify: {review.Candidates.Count}. Double-click one to open it on the site.";
        if (review.Deleted.Count > 0)
        {
            CandidatesText.Text = review.Candidates.Count == 0
                ? $"No candidates are left. Deleted: {review.Deleted.Count}."
                : $"{CandidatesText.Text} Deleted: {review.Deleted.Count}.";
        }

        Fill(Excluded, review.Excluded.Select(e => new ExcludedRow(
            e.Chat, Labels.Title(e.Chat), Mark(e.Chat), string.Join(". ", e.Reasons.Select(Labels.Reason)))));
        ExcludedText.Text = $"Checked chats that do not qualify: {review.Excluded.Count}.";
        var hasExcluded = review.Excluded.Count > 0;
        ExcludedPart.Visibility = hasExcluded ? Visibility.Visible : Visibility.Collapsed;
        ExcludedSpace.Height = new GridLength(hasExcluded ? 1 : 0, GridUnitType.Star);
        UpdateMarkButton();
        UpdateDeleteButton();
    }

    private void UpdateDeleteButton()
    {
        // The box reports its first value while the page is still being made.
        if (PauseBox is null || DeleteButton is null || DeleteNote is null)
        {
            return;
        }

        DeleteButton.Content = $"Delete selected chats ({_picked.Count})";
        DeleteNote.Text = Maximum is not { } maximum
                ? $"The maximum must be a number from {BulkDeleteSettings.Smallest} to {BulkDeleteSettings.Largest}."
            : Pause is null
                ? $"The seconds must be a number from {BulkDeleteSettings.ShortestPause} to {BulkDeleteSettings.LongestPause}."
            : _picked.Count > maximum ? $"At most {maximum} in one run. Clear some check boxes or change the maximum."
            : !AppFolder.IsTest ? "Not available yet: it is still being tested with test chats."
            : _picked.Count == 0 ? "Check the chats that you want to delete."
            : "";
        DeleteButton.IsEnabled = DeleteNote.Text.Length == 0;
        SelectAllButton.IsEnabled = _picked.Count < _candidates.Count;
        ClearButton.IsEnabled = _picked.Count > 0;
    }

    private void OnSelectAll(object sender, RoutedEventArgs e)
    {
        _picked.UnionWith(_candidates.Select(c => c.Id));
        ShowPicked();
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        _picked.Clear();
        ShowPicked();
    }

    private void ShowPicked()
    {
        Candidates.Items.Refresh();
        UpdateDeleteButton();
    }

    private static int? Number(TextBox box, int smallest, int largest) =>
        int.TryParse(box.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
        && number >= smallest && number <= largest ? number : null;

    private void OnSettingChanged(object sender, TextChangedEventArgs e)
    {
        UpdateDeleteButton();

        // While the page is still being made, the second box is empty or does not exist.
        if (PauseBox is null || Maximum is not { } maximum || Pause is not { } pause)
        {
            return;
        }

        var settings = new BulkDeleteSettings(maximum, pause);
        if (settings == BulkDeleteSettings.Load(_settingsPath))
        {
            return;
        }

        try
        {
            settings.Save(_settingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It still counts until the page is closed.
            DeleteNote.Text = $"The setting could not be saved for the next time. {ex.Message}";
        }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (Maximum is { } maximum && Pause is { } pause)
        {
            DeleteRequested?.Invoke([.. _candidates.Where(c => _picked.Contains(c.Id))], new BulkDeleteSettings(maximum, pause));
        }
    }

    private string? Mark(Conversation chat) => Labels.Mark(_list.StateOf(chat));

    // Changes only the rows that differ, so that the list keeps its selection and scroll position.
    private static void Fill(ListView view, IEnumerable<ReviewRow> rows)
    {
        var wanted = rows.ToList();
        for (var i = 0; i < wanted.Count; i++)
        {
            while (i < view.Items.Count && wanted.FindIndex(i, r => r.Chat.Id == Row(i).Chat.Id) < 0)
            {
                view.Items.RemoveAt(i);
            }

            if (i == view.Items.Count || Row(i).Chat.Id != wanted[i].Chat.Id)
            {
                view.Items.Insert(i, wanted[i]);
            }
            else if (Row(i).Mark != wanted[i].Mark)
            {
                view.Items[i] = wanted[i];
            }
        }

        while (view.Items.Count > wanted.Count)
        {
            view.Items.RemoveAt(wanted.Count);
        }

        ReviewRow Row(int index) => (ReviewRow)view.Items[index];
    }

    private void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        // Only one of the lists has a selection, so that the buttons can never open another chat than the one just clicked.
        var other = sender == Candidates ? Excluded : Candidates;
        if (((ListView)sender).SelectedItem is not null)
        {
            other.SelectedItem = null;
        }

        UpdateMarkButton();
        SelectedChatChanged?.Invoke();
    }

    private void UpdateMarkButton() => MarkButton.IsEnabled = SelectedChat is { } chat && _list.CanCheck(chat);

    private void OnMark(object sender, RoutedEventArgs e)
    {
        if (SelectedChat is { } chat)
        {
            MarkRequested?.Invoke(chat);
        }
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ListClicks.Row<ReviewRow>((ListView)sender, e) is { } row)
        {
            OpenChatRequested?.Invoke(row.Chat);
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SelectedChat is { } chat)
        {
            OpenChatRequested?.Invoke(chat);
            e.Handled = true;
        }
    }

    // Screen readers use the text of a row as its name.
    private sealed record CandidateRow(
        Conversation Chat, string Title, string? Mark, string LastMessage, string Project, string Messages, bool IsCandidate,
        ReviewPage Page)
        : ReviewRow(Chat, Title, Mark)
    {
        /// <summary>A deleted chat has no check box.</summary>
        public Visibility BoxVisibility => IsCandidate ? Visibility.Visible : Visibility.Collapsed;

        public bool IsPicked
        {
            get => Page._picked.Contains(Chat.Id);
            set
            {
                if (value && IsCandidate)
                {
                    Page._picked.Add(Chat.Id);
                }
                else
                {
                    Page._picked.Remove(Chat.Id);
                }

                Page.UpdateDeleteButton();
            }
        }

        public override string ToString() => Mark is null ? Title : $"{Title}: {Mark}";
    }

    private sealed record ExcludedRow(Conversation Chat, string Title, string? Mark, string Reasons)
        : ReviewRow(Chat, Title, Mark)
    {
        public override string ToString() => Mark is null ? $"{Title}: {Reasons}" : $"{Title}: {Mark}. {Reasons}";
    }

    private abstract record ReviewRow(Conversation Chat, string Title, string? Mark);
}
