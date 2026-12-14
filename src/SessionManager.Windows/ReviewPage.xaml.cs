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

    /// <param name="chats">The chats that were checked and shown when the user asked for the review.</param>
    public ReviewPage(ChatList list, IReadOnlyList<Conversation> chats)
    {
        _list = list;
        _chats = chats;
        InitializeComponent();
        Refresh();
    }

    public event Action? SelectedChatChanged;

    public event Action<Conversation>? OpenChatRequested;

    public event Action<Conversation>? MarkRequested;

    public Conversation? SelectedChat => ((Candidates.SelectedItem ?? Excluded.SelectedItem) as ReviewRow)?.Chat;

    /// <summary>Shows the review again after a chat was marked or a mark was undone.</summary>
    public void Refresh()
    {
        var review = _list.Review(_chats);
        var zone = TimeZoneInfo.Local;
        var listed = review.Candidates.Concat(review.Deleted).ToHashSet();
        Fill(Candidates, _chats.Where(listed.Contains).Select(c => new CandidateRow(c, Labels.Title(c), Mark(c),
            Labels.Time(c.LastMessage, zone), Labels.Project(c.Membership), Labels.Messages(c))));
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
        Conversation Chat, string Title, string? Mark, string LastMessage, string Project, string Messages)
        : ReviewRow(Chat, Title, Mark)
    {
        public override string ToString() => Mark is null ? Title : $"{Title}: {Mark}";
    }

    private sealed record ExcludedRow(Conversation Chat, string Title, string? Mark, string Reasons)
        : ReviewRow(Chat, Title, Mark)
    {
        public override string ToString() => Mark is null ? $"{Title}: {Reasons}" : $"{Title}: {Mark}. {Reasons}";
    }

    private abstract record ReviewRow(Conversation Chat, string Title, string? Mark);
}
