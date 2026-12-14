using System.ComponentModel;
using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>One line of the chat list. The check mark and the mark themselves are kept in the <see cref="ChatList"/>.</summary>
/// <param name="checkChanged">Called when the user changes the check mark, in whatever way.</param>
public sealed class ChatRow(Conversation chat, ChatList list, TimeZoneInfo zone, Action checkChanged) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public Conversation Chat => chat;

    public string Title { get; } = Labels.Title(chat);

    public string? Mark => Labels.Mark(list.StateOf(chat));

    public string LastMessage { get; } = Labels.Time(chat.LastMessage, zone);

    public string Project { get; } = Labels.Project(chat.Membership);

    public string Archived { get; } = Labels.Archived(chat.Archived);

    public string Messages { get; } = Labels.Messages(chat);

    /// <summary>A deleted chat cannot be checked.</summary>
    public bool CanCheck => list.CanCheck(chat);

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

    /// <summary>Shows the check mark and the label again after they were changed in the list.</summary>
    public void Refresh()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanCheck)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Mark)));
    }

    // Screen readers use this as the name of the row.
    public override string ToString() => Mark is { } mark ? $"{Title}: {mark}" : Title;
}
