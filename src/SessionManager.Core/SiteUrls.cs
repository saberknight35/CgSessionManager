namespace SessionManager.Core;

/// <summary>Where a link that asks for its own window should open.</summary>
public enum NewWindowTarget
{
    App,
    SystemBrowser,
    Blocked
}

/// <summary>The only addresses the app may open itself, and the rule for links that ask for a new window.</summary>
public static class SiteUrls
{
    // Sign-in pages that may ask for their own window. They must stay in the app to share its profile (D12).
    private static readonly HashSet<string> SignInHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "auth.openai.com",
        "accounts.google.com",
        "appleid.apple.com",
        "login.live.com",
        "login.microsoftonline.com"
    };

    public static Uri Home { get; } = new("https://chatgpt.com/");

    /// <summary>
    /// The chat shown at <paramref name="page"/>, or the front page if it is not a chat (D11).
    /// The address is always built here from a parsed ID, never copied from the page.
    /// </summary>
    public static Uri ChatOrHome(string? page)
    {
        if (!Uri.TryCreate(page, UriKind.Absolute, out var uri) || !IsSite(uri))
        {
            return Home;
        }

        // "/c/<id>", or "/g/<project or GPT>/c/<id>".
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return (parts.Length >= 2 && parts[^2] == "c" ? ForChat(parts[^1]) : null) ?? Home;
    }

    /// <summary>Whether this is any page of ChatGPT itself, and not for example a sign-in page.</summary>
    public static bool IsOfficialSite(string? page) => Uri.TryCreate(page, UriKind.Absolute, out var uri) && IsSite(uri);

    /// <summary>Whether this is a page of a project, such as a chat in it.</summary>
    public static bool IsInProject(string? page) =>
        Uri.TryCreate(page, UriKind.Absolute, out var uri) && IsSite(uri)
        && uri.AbsolutePath.StartsWith("/g/g-p-", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether this is the front page, which the site also shows instead of a chat if nobody is signed in.</summary>
    public static bool IsHome(string? page) =>
        Uri.TryCreate(page, UriKind.Absolute, out var uri) && IsSite(uri) && uri.AbsolutePath == "/";

    /// <summary>The address of a chat, or null if the ID does not have the usual form of a chat ID (D19).</summary>
    public static Uri? ForChat(string id) =>
        // Guid parsing also accepts capitals, spaces and a few odd notations. The result must give the same text again, so
        // that two chats can never share an address and one cannot be deleted in place of the other.
        Guid.TryParseExact(id, "D", out var parsed) && parsed.ToString("D") == id
            ? new Uri(Home, $"c/{id}")
            : null;

    /// <summary>Decides where a link that asks for a new window opens (D12).</summary>
    public static NewWindowTarget ForNewWindow(string? link)
    {
        // Sign-in windows often start blank.
        if (string.IsNullOrEmpty(link))
        {
            return NewWindowTarget.App;
        }

        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri))
        {
            return NewWindowTarget.Blocked;
        }

        // The site shows its own files through blob links.
        if ((uri.Scheme == "about" && uri.AbsolutePath.Equals("blank", StringComparison.OrdinalIgnoreCase))
            || uri.AbsoluteUri.StartsWith($"blob:{Home}", StringComparison.Ordinal))
        {
            return NewWindowTarget.App;
        }

        if (IsSite(uri) || (IsPlainHttps(uri) && SignInHosts.Contains(uri.Host)))
        {
            return NewWindowTarget.App;
        }

        return uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp
            ? NewWindowTarget.SystemBrowser
            : NewWindowTarget.Blocked;
    }

    private static bool IsSite(Uri uri) => IsPlainHttps(uri) && uri.Host == Home.Host;

    private static bool IsPlainHttps(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0;
}
