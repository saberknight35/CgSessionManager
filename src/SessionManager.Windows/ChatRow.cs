using System.ComponentModel;
using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>One line of the chat list. The check mark itself is kept in the <see cref="ChatList"/>.</summary>
/// <param name="checkChanged">Called when the user changes the check mark, in whatever way.</param>
public sealed class ChatRow(Conversation chat, ChatList list, TimeZoneInfo zone, Action checkChanged) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public Conversation Chat => chat;

    public string Title { get; } = Labels.Title(chat);

    public string LastMessage { get; } = Labels.Time(chat.LastMessage, zone);

    public string Project { get; } = Labels.Project(chat.Membership);

    public string Archived { get; } = Labels.Archived(chat.Archived);

    public string Messages { get; } = Labels.Messages(chat);

    public bool IsChecked
    {
        get => list.IsChecked(chat);
        set
        {
            list.SetChecked(chat, value);
            Refresh();
            checkChanged();
        }
    }

    /// <summary>Shows the check mark again after it was changed in the list.</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));

    // Screen readers use this as the name of the row.
    public override string ToString() => Title;
}
