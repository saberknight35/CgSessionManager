using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>A page that lists imported chats. "New window" and "Browser" open the selected one (D23).</summary>
internal interface IChatPage
{
    event Action? SelectedChatChanged;

    Conversation? SelectedChat { get; }
}
