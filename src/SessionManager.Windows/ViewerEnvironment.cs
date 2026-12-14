using System.IO;
using Microsoft.Web.WebView2.Core;

namespace SessionManager.Windows;

/// <summary>The one browser environment, and so the one profile and sign-in, that all viewers share.</summary>
internal static class ViewerEnvironment
{
    private static readonly string ProfileFolder = Path.Combine(AppFolder.Location, "WebView2Profile");

    private static Task<CoreWebView2Environment>? _shared;

    /// <summary>Call on the UI thread. A failed attempt is not kept, so the next viewer tries again.</summary>
    public static Task<CoreWebView2Environment> GetAsync()
    {
        if (_shared is null || _shared.IsFaulted)
        {
            _shared = CreateAsync();
        }

        return _shared;
    }

    private static async Task<CoreWebView2Environment> CreateAsync()
    {
        var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: ProfileFolder);

        // The browser process ends after a crash or when the last viewer closes. Start fresh after that.
        environment.BrowserProcessExited += (_, _) =>
        {
            if (_shared is { IsCompletedSuccessfully: true } shared && shared.Result == environment)
            {
                _shared = null;
            }
        };
        return environment;
    }
}
