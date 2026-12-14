using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>Shows the official site. The app only picks the first address; the user does everything else.</summary>
public partial class SiteViewer : UserControl, IDisposable
{
    private const string Stopped = "The viewer stopped unexpectedly. Close it and open it again.";

    private string? _page;
    private bool _disposed;

    public SiteViewer()
    {
        InitializeComponent();
    }

    public event Action<string>? TitleChanged;

    /// <summary>The page asked to close itself, as sign-in windows do when they finish.</summary>
    public event Action? CloseRequested;

    /// <summary>The chat on screen, or the front page if this is not a chat.</summary>
    public Uri ChatOrHome => SiteUrls.ChatOrHome(_page);

    /// <summary>The site shows its front page, as it does instead of a chat if nobody is signed in.</summary>
    public bool ShowsHome => SiteUrls.IsHome(_page);

    /// <summary>The viewer shows an error instead of the site, and cannot be used again.</summary>
    public bool HasFailed { get; private set; }

    public async Task OpenAsync(Uri address)
    {
        ShowAddress(address.AbsoluteUri);
        var core = await PrepareAsync();
        core?.Navigate(address.AbsoluteUri);
    }

    /// <summary>Loads another address. Does nothing if the viewer has not started.</summary>
    public void GoTo(Uri address)
    {
        if (_disposed || HasFailed)
        {
            return;
        }

        try
        {
            Web.CoreWebView2?.Navigate(address.AbsoluteUri);
        }
        catch (InvalidOperationException)
        {
            // The browser process has ended, but its event has not arrived yet.
            ShowMessage(Stopped);
        }
    }

    /// <summary>Starts the browser without loading a page. Returns null if it failed or the viewer was closed.</summary>
    /// <param name="environment">Only for windows opened by a page, which must use the environment of that page.</param>
    public async Task<CoreWebView2?> PrepareAsync(CoreWebView2Environment? environment = null)
    {
        try
        {
            environment ??= await ViewerEnvironment.GetAsync();
            if (_disposed)
            {
                return null;
            }

            await Web.EnsureCoreWebView2Async(environment);
            if (_disposed)
            {
                return null;
            }

            var core = Web.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.SourceChanged += (_, _) => ShowAddress(core.Source);
            core.DocumentTitleChanged += (_, _) => TitleChanged?.Invoke(core.DocumentTitle);
            core.WindowCloseRequested += (_, _) => CloseRequested?.Invoke();
            core.NewWindowRequested += OnNewWindowRequested;
            core.ProcessFailed += OnProcessFailed;
            return core;
        }
        catch (Exception) when (_disposed)
        {
            // Closing the tab or window interrupts startup.
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowMessage(
                "The Microsoft Edge WebView2 Runtime is not installed, so ChatGPT cannot be shown here. "
                + "Install it from Microsoft, then close this and open it again. "
                + "The Browser button in the main window still works.");
        }
        catch (Exception ex)
        {
            ShowMessage($"The viewer could not start. Close it and open it again.\n\n{ex.Message}");
        }

        return null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Web.Dispose();
        GC.SuppressFinalize(this);
    }

    private async void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        switch (SiteUrls.ForNewWindow(e.Uri))
        {
            case NewWindowTarget.SystemBrowser when e.IsUserInitiated:
                SystemBrowser.Open(new Uri(e.Uri));
                break;
            case NewWindowTarget.App:
                await OpenWindowForPageAsync(e);
                break;
        }
    }

    private async Task OpenWindowForPageAsync(CoreWebView2NewWindowRequestedEventArgs e)
    {
        CoreWebView2Deferral? deferral = null;
        ViewerWindow? window = null;
        try
        {
            deferral = e.GetDeferral();
            var environment = Web.CoreWebView2.Environment;
            window = new ViewerWindow();
            if (e.WindowFeatures.HasSize)
            {
                window.Width = Math.Clamp(e.WindowFeatures.Width, 400, 1200);
                window.Height = Math.Clamp(e.WindowFeatures.Height, 400, 900);
            }

            window.Show();
            var core = await window.Viewer.PrepareAsync(environment);
            if (core is not null)
            {
                e.NewWindow = core;
            }
        }
        catch (Exception) when (_disposed)
        {
            // The page that asked for this window was closed while it was starting.
            window?.Close();
        }
        catch (Exception ex)
        {
            window?.Viewer.ShowMessage($"This window could not be opened. Close it and try again.\n\n{ex.Message}");
        }

        try
        {
            deferral?.Complete();
        }
        catch (Exception)
        {
            // Nothing is waiting any more if the page that asked was closed.
        }
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        // The browser shows its own error page for lesser failures.
        if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            ShowMessage(Stopped);
        }
    }

    private void ShowAddress(string page)
    {
        _page = page;

        // Only the site, in the plain form that exposes look-alike letters.
        Site.Text = Uri.TryCreate(page, UriKind.Absolute, out var uri) && uri.Host.Length > 0
            ? $"Site: {uri.Scheme}://{uri.IdnHost}"
            : $"Site: {page}";
    }

    private void ShowMessage(string text)
    {
        HasFailed = true;
        Web.Visibility = Visibility.Collapsed;
        Message.Text = text;
        Message.Visibility = Visibility.Visible;
    }
}
