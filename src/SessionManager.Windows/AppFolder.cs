using System.IO;

namespace SessionManager.Windows;

/// <summary>Where the app keeps the browser profile and the imported chats.</summary>
internal static class AppFolder
{
    public static string Location { get; private set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChatGPTSessionManager");

    /// <summary>
    /// <c>--data-folder &lt;full path&gt;</c> keeps a test apart from the user's own chats and sign-in. Returns false for
    /// anything else, because a mistyped option must not make a test use the user's own data.
    /// </summary>
    public static bool TryUse(string[] arguments)
    {
        if (arguments.Length == 0)
        {
            return true;
        }

        if (arguments is not ["--data-folder", var folder] || !Path.IsPathFullyQualified(folder))
        {
            return false;
        }

        Location = folder;
        return true;
    }
}
