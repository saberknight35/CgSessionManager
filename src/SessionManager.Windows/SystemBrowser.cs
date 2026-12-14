using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace SessionManager.Windows;

internal static class SystemBrowser
{
    public static void Open(Uri address)
    {
        // Windows would run other kinds of address as programs or files.
        if (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp)
        {
            return;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            MessageBox.Show(
                $"The system browser could not be opened.\n\n{ex.Message}",
                "ChatGPT Session Manager",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}
