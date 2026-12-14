using System.Windows;
using System.Windows.Input;

namespace SessionManager.Windows;

/// <summary>A separate window that shares the sign-in of the tabs.</summary>
public partial class ViewerWindow : Window
{
    public ViewerWindow()
    {
        InitializeComponent();
        Viewer.TitleChanged += title => Title = string.IsNullOrWhiteSpace(title) ? "ChatGPT" : title;
        Viewer.CloseRequested += CloseSoon;
        Closed += (_, _) => Viewer.Dispose();
    }

    private void OnClose(object sender, ExecutedRoutedEventArgs e) => CloseSoon();

    // The request can come from inside a browser event, where the browser must not be disposed.
    private void CloseSoon() => Dispatcher.BeginInvoke(Close);
}
