using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>Read-only: which of the checked chats qualify as deletion candidates, and why the others do not (D20).</summary>
public partial class ReviewPage : UserControl, IChatPage
{
    public ReviewPage(DeletionReview review)
    {
        InitializeComponent();
        var zone = TimeZoneInfo.Local;
        Candidates.ItemsSource = review.Candidates.Select(c => new CandidateRow(
            c, Labels.Title(c), Labels.Time(c.LastMessage, zone), Labels.Project(c.Membership), Labels.Messages(c))).ToList();
        CandidatesText.Text = review.Candidates.Count == 0
            ? "None of the checked chats qualify."
            : $"Chats that qualify: {review.Candidates.Count}. Double-click one to open it on the site.";

        Excluded.ItemsSource = review.Excluded.Select(e => new ExcludedRow(
            e.Chat, Labels.Title(e.Chat), string.Join(". ", e.Reasons.Select(Labels.Reason)))).ToList();
        ExcludedText.Text = $"Checked chats that do not qualify: {review.Excluded.Count}.";
        if (review.Excluded.Count == 0)
        {
            ExcludedPart.Visibility = Visibility.Collapsed;
            ExcludedSpace.Height = new GridLength(0);
        }
    }

    public event Action? SelectedChatChanged;

    public event Action<Conversation>? OpenChatRequested;

    public Conversation? SelectedChat => ((Candidates.SelectedItem ?? Excluded.SelectedItem) as ReviewRow)?.Chat;

    private void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        // Only one of the lists has a selection, so that the buttons can never open another chat than the one just clicked.
        var other = sender == Candidates ? Excluded : Candidates;
        if (((ListView)sender).SelectedItem is not null)
        {
            other.SelectedItem = null;
        }

        SelectedChatChanged?.Invoke();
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
    private sealed record CandidateRow(Conversation Chat, string Title, string LastMessage, string Project, string Messages)
        : ReviewRow(Chat)
    {
        public override string ToString() => Title;
    }

    private sealed record ExcludedRow(Conversation Chat, string Title, string Reasons) : ReviewRow(Chat)
    {
        public override string ToString() => $"{Title}: {Reasons}";
    }

    private abstract record ReviewRow(Conversation Chat);
}
