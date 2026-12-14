using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>The only way to start a run of bulk delete. The user types the number of chats to allow it.</summary>
public partial class ConfirmDeleteWindow : Window
{
    private readonly string _number;

    public ConfirmDeleteWindow(IReadOnlyList<Conversation> chats, DateTimeOffset importedAt)
    {
        InitializeComponent();
        _number = chats.Count.ToString(CultureInfo.InvariantCulture);
        Question.Text = chats.Count == 1 ? "Delete this chat from your ChatGPT account?"
            : $"Delete these {_number} chats from your ChatGPT account?";
        NumberLabel.Content = $"To go on, type the number of chats ({_number}):";
        Age.Text = $"{Labels.ImportAge(importedAt, DateTimeOffset.Now, TimeZoneInfo.Local)}. A chat that you continued after the "
            + "export looks older here than it is. It is deleted too, with its new messages.";
        Chats.ItemsSource = chats.Select(c => new Row(Labels.Title(c), Labels.Time(c.LastMessage, TimeZoneInfo.Local))).ToList();
        Loaded += (_, _) => NumberBox.Focus();
    }

    private void OnNumberChanged(object sender, TextChangedEventArgs e) => DeleteButton.IsEnabled = NumberBox.Text.Trim() == _number;

    private void OnDelete(object sender, RoutedEventArgs e) => DialogResult = true;

    private sealed record Row(string Title, string LastMessage)
    {
        public override string ToString() => Title;
    }
}
