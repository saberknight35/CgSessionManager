using SessionManager.Core;

namespace SessionManager.Smoke;

internal static class SiteUrlChecks
{
    public static void Run()
    {
        void InProject(bool expected, string? page) => Test.Check($"in a project: {page}", expected, SiteUrls.IsInProject(page));
        InProject(true, "https://chatgpt.com/g/g-p-abc-name/c/11111111-2222-3333-4444-555555555555");
        InProject(true, "https://chatgpt.com/g/g-p-abc/project");
        InProject(false, "https://chatgpt.com/g/g-abc/c/11111111-2222-3333-4444-555555555555");
        InProject(false, "https://chatgpt.com/c/g-p-abc");
        InProject(false, "https://example.com/g/g-p-abc");
        InProject(false, null);

        void Official(bool expected, string? page) => Test.Check($"official site: {page}", expected, SiteUrls.IsOfficialSite(page));
        Official(true, "https://chatgpt.com/c/11111111-2222-3333-4444-555555555555");
        Official(false, "https://auth.openai.com/log-in");
        Official(false, "https://chatgpt.com.example.com/");
        Official(false, "http://chatgpt.com/");
        Official(false, "about:blank");
        Official(false, null);

        const string id = "11111111-2222-3333-4444-555555555555";
        const string chat = $"https://chatgpt.com/c/{id}";
        const string home = "https://chatgpt.com/";

        void Page(string name, string? page, string expected) =>
            Test.Check($"page: {name}", expected, SiteUrls.ChatOrHome(page).AbsoluteUri);

        Page("chat", chat, chat);
        Page("chat with query and fragment", $"{chat}?model=x#end", chat);
        Page("chat inside a project", $"https://chatgpt.com/g/g-p-abc/c/{id}", chat);
        Page("front page", home, home);
        Page("no page", null, home);
        Page("settings", "https://chatgpt.com/#settings", home);
        Page("ID that is not a chat ID", "https://chatgpt.com/c/not-an-id", home);
        Page("other site", $"https://example.com/c/{id}", home);
        Page("look-alike site", $"https://chatgpt.com.example.com/c/{id}", home);
        Page("site name as user name", $"https://chatgpt.com@example.com/c/{id}", home);
        Page("unencrypted", $"http://chatgpt.com/c/{id}", home);

        void Front(string name, string? page, bool expected) =>
            Test.Check($"front page: {name}", expected, SiteUrls.IsHome(page));

        Front("plain", home, true);
        Front("with query", "https://chatgpt.com/?model=x", true);
        Front("chat", chat, false);
        Front("project", "https://chatgpt.com/g/g-p-abc/project", false);
        Front("sign-in", "https://auth.openai.com/", false);
        Front("no page", null, false);

        void Id(string name, string chatId, string? expected) =>
            Test.Check($"chat ID: {name}", expected, SiteUrls.ForChat(chatId)?.AbsoluteUri);

        Id("usual form", id, chat);
        Id("capitals", "AAAAAAAA-2222-3333-4444-555555555555", null);
        Id("empty", "", null);
        Id("too short", id[..^1], null);
        Id("no hyphens", id.Replace("-", ""), null);
        Id("braces", $"{{{id}}}", null);
        Id("spaces around it", $" {id} ", null);
        Id("number notation", "0x111111-2222-3333-4444-555555555555", null);
        Id("path", $"../{id}", null);
        Id("query", $"{id}?x=1", null);
        Id("other address", $"https://example.com/c/{id}", null);

        void Link(string name, string? link, NewWindowTarget expected) =>
            Test.Check($"link: {name}", expected, SiteUrls.ForNewWindow(link));

        Link("chat", chat, NewWindowTarget.App);
        Link("Google sign-in", "https://accounts.google.com/o/oauth2/v2/auth?x=1", NewWindowTarget.App);
        Link("blank window", "about:blank", NewWindowTarget.App);
        Link("blank window with fragment", "about:blank#x", NewWindowTarget.App);
        Link("blank window in capitals", "ABOUT:BLANK", NewWindowTarget.App);
        Link("no address", "", NewWindowTarget.App);
        Link("other browser page", "about:settings", NewWindowTarget.Blocked);
        Link("site file", "blob:https://chatgpt.com/abc", NewWindowTarget.App);
        Link("other site file", "blob:https://example.com/abc", NewWindowTarget.Blocked);
        Link("article", "https://example.com/news", NewWindowTarget.SystemBrowser);
        Link("unencrypted article", "http://example.com/news", NewWindowTarget.SystemBrowser);
        Link("look-alike sign-in", "https://accounts.google.com.example.com/", NewWindowTarget.SystemBrowser);
        Link("local file", "file:///C:/Windows/notepad.exe", NewWindowTarget.Blocked);
        Link("program link", "ms-settings:privacy", NewWindowTarget.Blocked);
        Link("script", "javascript:alert(1)", NewWindowTarget.Blocked);
        Link("not an address", "not an address", NewWindowTarget.Blocked);
    }
}
