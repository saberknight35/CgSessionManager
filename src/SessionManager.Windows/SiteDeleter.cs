using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>
/// The only place that may run scripts on the official site (D31, Docs/BULK_DELETE_SPEC.md section 6). The scripts are fixed
/// and read no cookies, tokens, site storage or messages. The only value that is put into one is a chat ID in the usual form.
/// </summary>
/// <remarks>
/// What the steps look for comes from the check of the site on 2026-12-15 (section 8). Every script that clicks first checks
/// the whole page again, so nothing can change between the check and the click.
/// </remarks>
internal sealed class SiteDeleter : IDeletionSite
{
    /// <summary>Shorter than the limit of a step, so that a step can still say what was missing.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    /// <summary>How long a deleted chat may stay on screen before the app takes it for still there.</summary>
    private static readonly TimeSpan GonePatience = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

    private readonly CoreWebView2 _core;
    private Uri? _chat;
    private bool _stopped;

    public SiteDeleter(CoreWebView2 core)
    {
        _core = core;
        core.ProcessFailed += (_, e) => _stopped |= e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited
            or CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive;
    }

    /// <summary>
    /// Lists the buttons, menus and windows that are visible, with their names and states. Titles of chats, names of projects
    /// and everything the script does not know to be part of the site are replaced or left out. Labels in the sidebar, where
    /// the name of the user is, are never part of the result.
    /// </summary>
    private const string DescribeScript = """
        (() => {
          const clean = s => (s || "").replace(/\s+/g, " ").trim();
          const visible = e => {
            const box = e.getBoundingClientRect();
            return box.width > 0 && box.height > 0 && getComputedStyle(e).visibility !== "hidden";
          };

          const overlay = '[role="dialog"], [role="alertdialog"], [role="menu"]';
          const written = 'article, [data-message-author-role], [data-testid^="conversation-turn"], form, textarea, [contenteditable]';
          const zoneOf = e =>
            e.closest('[role="dialog"], [role="alertdialog"]') ? "window"
            : e.closest('[role="menu"]') ? "menu"
            : e.closest('nav, aside, [id*="sidebar"], [id="history"]') ? "sidebar"
            : e.closest('header, [id="page-header"]') ? "header"
            : "page";

          // What the user wrote can turn up in the name of a control. It is found through the links to chats and projects.
          // \u0001 stands for such a title, \u0002 for other text that is not known to be part of the site.
          const secrets = new Map();
          const addSecret = s => {
            const text = clean(s);
            for (const part of [text, ...text.split(" - "), ...text.split(" | ")]) {
              if (part.length > 1 && part !== "ChatGPT") secrets.set(part, "\u0001");
            }
          };
          addSecret(document.title);
          for (const a of document.querySelectorAll('a[href*="/c/"], a[href*="/g/"]')) {
            addSecret(a.innerText);
            addSecret(a.getAttribute("aria-label"));
            addSecret(a.getAttribute("title"));
          }
          // The title of the chat is a button itself, and an older chat has no link in the sidebar. So the text of a button
          // in the sidebar, in the header or with a menu counts as written by the user, unless it is a known word of the site.
          const siteWords = ["chatgpt", "share", "log in", "sign up", "sign up for free", "get plus", "upgrade", "plus", "free",
            "new chat", "temporary chat", "search", "search chats", "library", "space", "projects", "new project", "plugins",
            "apps", "gpts", "more", "show more", "show less", "pinned", "recents", "chats"];
          for (const e of document.querySelectorAll('button, [role="button"], [aria-haspopup]')) {
            const zone = zoneOf(e);
            if (zone === "window" || zone === "menu" || e.closest(written)) continue;
            if (zone === "page" && !e.hasAttribute("aria-haspopup")) continue;
            for (const part of [e.innerText, ...(e.innerText || "").split("\n")].map(clean)) {
              if (part.length > 2 && !secrets.has(part) && !siteWords.includes(part.toLowerCase())) secrets.set(part, "\u0002");
            }
          }
          const ordered = [...secrets].sort((a, b) => b[0].length - a[0].length);
          const masked = s => s
            .replace(/[0-9a-f]{8}-[0-9a-f-]{20,}/gi, "<id>")
            .replace(/g-p-[\w-]+/g, "<project>")
            .replace(/\d{4,}/g, "<number>");
          const safe = s => {
            let text = clean(s);
            for (const [secret, sign] of ordered) {
              for (let at; (at = text.toLowerCase().indexOf(secret.toLowerCase())) >= 0;) {
                text = text.slice(0, at) + sign + text.slice(at + secret.length);
              }
            }
            text = masked(text.replace(/\u0001/g, "<title>").replace(/\u0002/g, "<other text>"));
            return text.length > 80 ? `<text of ${text.length} characters>` : text;
          };
          const pattern = address => {
            const url = new URL(address, location.href);
            if (url.origin !== location.origin) return "<another site>";
            const parts = url.pathname.split("/").filter(p => p);
            const known = ["c", "g", "project"];
            return "/" + parts.map((p, i) =>
              known.includes(p) ? p
              : parts[i - 1] === "c" ? "<id>"
              : parts[i - 1] === "g" ? (p.startsWith("g-p-") ? "<project>" : "<gpt>")
              : "<other>").join("/");
          };

          const lines = new Map();
          const add = line => lines.set(line, (lines.get(line) || 0) + 1);

          // The menu that opens next to "Move to project" lists the names of projects.
          const inSubmenu = e => {
            const menu = e.closest('[role="menu"]');
            const opener = document.getElementById(menu?.getAttribute("aria-labelledby") ?? "");
            return opener?.getAttribute("role") === "menuitem" || !!menu?.parentElement?.closest('[role="menu"]');
          };

          const controls = 'button, [role="button"], [aria-haspopup], [role="menuitem"], [role="checkbox"], [role="switch"], '
            + 'input[type="checkbox"], [role="alert"], [role="dialog"], [role="alertdialog"], [role="menu"], '
            + 'iframe, a[href*="/c/"], a[href*="/g/"], a[href*="login"]';
          for (const e of document.querySelectorAll(controls)) {
            const zone = zoneOf(e);
            if (!visible(e) || (!e.closest(overlay) && e.closest(written))) continue;

            const tag = e.tagName.toLowerCase();
            const role = e.getAttribute("role");
            const facts = [zone, tag];
            const fact = (name, value) => { if (value !== null && value !== "") facts.push(`${name}=${value}`); };
            fact("role", role);
            if (tag === "iframe") {
              fact("from", new URL(e.src || "about:blank", location.href).host);
              add(facts.join(" "));
              continue;
            }
            if (tag === "a") {
              fact("to", pattern(e.href));
              fact("current", e.getAttribute("aria-current"));
              add(facts.join(" "));
              continue;
            }
            if (inSubmenu(e)) {
              facts.push("in a second menu");
              add(facts.join(" "));
              continue;
            }
            fact("type", e.getAttribute("type"));
            fact("testid", masked(e.getAttribute("data-testid") || ""));
            if (e.id && !/radix|:|«|\d/.test(e.id)) fact("id", e.id);
            fact("popup", e.getAttribute("aria-haspopup"));
            fact("expanded", e.getAttribute("aria-expanded"));
            fact("state", e.getAttribute("data-state"));
            fact("checked", e.getAttribute("aria-checked") ?? (e.type === "checkbox" ? `${e.checked}` : null));
            if (e.disabled || e.getAttribute("aria-disabled") === "true") facts.push("disabled");

            // A button in the middle of the page without any sign of its own can be a suggestion based on earlier chats.
            const isKnown = zone !== "page" || e.hasAttribute("data-testid") || e.hasAttribute("aria-haspopup");
            if (zone !== "sidebar" && isKnown) fact("label", JSON.stringify(safe(e.getAttribute("aria-label"))).replace('""', ""));
            const isContainer = ["dialog", "alertdialog", "menu"].includes(role);
            if (isContainer) {
              const heading = e.querySelector("h1, h2, h3");
              if (heading) fact("heading", JSON.stringify(safe(heading.innerText)));
            } else if (zone === "window" || zone === "menu" || zone === "header" || role === "alert"
              || (zone === "page" && e.hasAttribute("aria-haspopup"))) {
              const label = e.labels?.[0] ?? (e.type === "checkbox" || role === "checkbox" ? e.closest("label") : null);
              fact("text", JSON.stringify(safe((label ?? e).innerText)).replace('""', ""));
            }
            add(facts.join(" "));
          }

          // Where the page shows the title of the chat, also if that is not a button by its markup.
          for (const e of document.querySelectorAll("body *")) {
            if (e.children.length || secrets.get(clean(e.textContent)) !== "\u0001" || !visible(e)) continue;
            const zone = zoneOf(e);
            if (zone === "sidebar" || inSubmenu(e) || (!e.closest(overlay) && e.closest(written))) continue;
            const chain = [];
            for (let p = e; p && p !== document.body && chain.length < 5; p = p.parentElement) {
              chain.push(p.tagName.toLowerCase() + (p.hasAttribute("aria-haspopup") ? "(popup)" : ""));
            }
            add(`${zone} shows <title> in ${chain.join(" < ")}`);
          }

          return [
            `address: ${pattern(location.href)}`,
            `language: ${document.documentElement.lang}`,
            ...[...lines].slice(0, 300).map(([line, count]) => count > 1 ? `${line} (${count} times)` : line)
          ].join("\n");
        })()
        """;

    /// <summary>Describes the page, or says why not. It runs nothing on other sites, such as a sign-in page.</summary>
    public async Task<string> DescribeAsync() =>
        SiteUrls.IsOfficialSite(_core.Source)
            ? JsonSerializer.Deserialize<string>(await _core.ExecuteScriptAsync(DescribeScript)) ?? "The page gave no answer."
            : "This is not a page of ChatGPT, so nothing was read.";

    /// <summary>
    /// What all steps share. <c>trouble()</c> gives the reason why no step can go on, or null. The menu of the user's account
    /// tells that somebody is signed in: signed out, the sidebar has no button with a menu.
    /// </summary>
    private const string Shared = """
        const chat = "<chat>";
        const clean = s => (s || "").replace(/\s+/g, " ").trim();
        const text = e => clean(e.innerText);
        const visible = e => {
          const box = e.getBoundingClientRect();
          return box.width > 0 && box.height > 0 && getComputedStyle(e).visibility !== "hidden";
        };
        const all = (what, root = document) => [...root.querySelectorAll(what)].filter(visible);
        const sidebar = 'nav, aside, [id*="sidebar"], [id="history"]';
        const path = () => location.pathname.split("/").filter(p => p);
        const onChat = () => location.origin === "https://chatgpt.com" && path().at(-2) === "c" && path().at(-1) === chat;
        const windows = () => all('[role="dialog"], [role="alertdialog"]');
        const titles = () => all('header button[aria-haspopup="menu"], [id="page-header"] button[aria-haspopup="menu"]')
          .filter(e => !e.closest(sidebar));
        // The site shows this in place of the messages. Messages, titles and the sidebar are passed over without reading them.
        const passed = sidebar + ', header, [id="page-header"], article, [data-message-author-role], '
          + '[data-testid^="conversation-turn"], form';
        const isLimited = () => [...document.querySelectorAll("body *")].some(e => !e.children.length && !e.closest(passed)
          && /^(a temporary limit is preventing this chat from loading\b|too many requests\.?$)/i.test(clean(e.textContent)) && visible(e));
        const trouble = () => {
          if (document.title === "Just a moment..." || all('iframe[src*="challenges.cloudflare.com"]').length) return "human";
          if (all('[role="alert"]').some(e => /too many requests/i.test(text(e))) || isLimited()) return "busy";
          const login = /^(log in|sign up|sign up for free)$/i;
          if (all('button, [role="button"], a:not([href*="/c/"]):not([href*="/g/"])').some(e => login.test(text(e)))) {
            return "signed out";
          }
          return /^en\b/i.test(document.documentElement.lang) ? null : "language";
        };
        """;

    private const string PageScript = """
        if (trouble()) return trouble();
        if (windows().length) return "unfamiliar";
        if (onChat()) {
          const found = titles();
          return found.length > 1 ? "several" : found.length && text(found[0]) ? "chat" : "no title";
        }
        const account = all('button[aria-haspopup="menu"]').some(e => e.closest(sidebar));
        return location.pathname === "/" && account ? "front page" : "other page";
        """;

    /// <summary>
    /// Reads the open menu of the chat. Only a menu in which every item is known can say that the chat is not in a project, so
    /// a new or renamed item can never hide one.
    /// </summary>
    private const string Menu = """
        const readMenu = () => {
          if (trouble()) return trouble();
          if (!onChat() || windows().length) return "unfamiliar";
          const inProject = a => {
            const parts = new URL(a.href, location.href).pathname.split("/").filter(p => p);
            return parts[0] === "g" && parts[1]?.startsWith("g-p-") && parts.at(-2) === "c" && parts.at(-1) === chat;
          };
          if ([...document.querySelectorAll('a[href*="/g/g-p-"]')].some(inProject)) return "project";
          const found = titles();
          if (found.length !== 1) return found.length ? "several" : "no title";
          const menus = all('[role="menu"]');
          if (menus.length !== 1) return menus.length ? "several" : "no menu";
          if (found[0].getAttribute("aria-expanded") !== "true") return "unfamiliar";

          // Some names are followed by a letter, the shortcut key.
          const items = all('[role^="menuitem"]', menus[0]);
          const names = items.map(e => text(e).replace(/ [A-Z]$/, ""));
          if (menus[0].querySelector('a[href*="/g/"]') || names.some(n => /^Remove from /.test(n))) return "project";
          const known = ["Rename", "Pin", "Unpin", "Lock", "Unlock", "Share", "Archive", "Delete", "Move to project"];
          if (!names.every(n => known.includes(n))) return "unfamiliar";
          const count = name => names.filter(n => n === name).length;
          if (count("Delete") > 1 || count("Move to project") > 1) return "several";
          if (!count("Delete") || !count("Move to project")) return "no item";
          return items[names.indexOf("Delete")].getAttribute("aria-disabled") === "true" ? "no item" : "no project";
        };
        """;

    /// <summary>The menu opens when the mouse button goes down, which a plain click does not do.</summary>
    private const string OpenMenuScript = """
        if (trouble()) return trouble();
        if (!onChat() || windows().length) return "unfamiliar";
        const found = titles();
        if (found.length !== 1) return found.length ? "several" : "no title";
        if (found[0].getAttribute("aria-expanded") === "true") return "done";
        found[0].dispatchEvent(new PointerEvent("pointerdown",
          { bubbles: true, cancelable: true, button: 0, buttons: 1, pointerType: "mouse", isPrimary: true }));
        return "done";
        """;

    private const string ReadMenuScript = Menu + "\nreturn readMenu();";

    private const string ChooseDeleteScript = Menu + """

        const state = readMenu();
        if (state !== "no project") return state;
        all('[role="menu"] [role^="menuitem"]').find(e => text(e).replace(/ [A-Z]$/, "") === "Delete").click();
        return "done";
        """;

    /// <summary>Reads the window that asks whether to delete the chat.</summary>
    private const string Window = """
        const choices = w => [...w.querySelectorAll('[role="checkbox"], [role="switch"], [role="radio"], input, select, textarea')];
        const confirmButtons = w => all('button[type="submit"]', w).filter(e => text(e) === "Delete chat");
        const readWindow = () => {
          if (trouble()) return trouble();
          if (!onChat()) return "unfamiliar";
          const found = windows();
          if (found.length !== 1) return found.length ? "several" : "no window";
          if (text(found[0].querySelector("h1, h2, h3") ?? found[0]) !== "Delete chat?") return "unfamiliar";
          const buttons = confirmButtons(found[0]);
          if (buttons.length !== 1) return buttons.length ? "several" : "no button";

          // One choice can be two elements: the one on screen, and a hidden box for the form.
          const roles = choices(found[0]).filter(e => e.hasAttribute("role"));
          const boxes = choices(found[0]).filter(e => !e.hasAttribute("role"));
          if (roles.length > 1 || boxes.length > 1) return "several";
          if (roles.some(e => e.getAttribute("role") !== "checkbox") || boxes.some(e => e.type !== "checkbox")) return "unfamiliar";
          const choice = roles[0] ?? boxes[0];
          if (choice) {
            const name = choice.labels?.[0] ?? choice.closest("label");
            if (!name || !/^Also delete files\b/.test(text(name))) return "unfamiliar";
            const isOff = (!roles.length || roles[0].getAttribute("aria-checked") === "false") && !boxes.some(e => e.checked);
            if (!isOff) return "files";
          }
          return buttons[0].disabled || buttons[0].getAttribute("aria-disabled") === "true" ? "not ready" : "ready";
        };
        """;

    private const string ReadWindowScript = Window + "\nreturn readWindow();";

    private const string KeepFilesScript = Window + """

        const state = readWindow();
        if (state !== "files") return state;
        const found = choices(windows()[0]);
        (found.find(e => e.hasAttribute("role")) ?? found[0]).click();
        return "done";
        """;

    /// <summary>The only script that deletes something.</summary>
    private const string ConfirmScript = Window + """

        const state = readWindow();
        if (state !== "ready") return state;
        confirmButtons(windows()[0])[0].click();
        return "done";
        """;

    private const string IsFinishedScript = """
        if (trouble()) return trouble();
        return windows().length ? "window" : onChat() ? "on chat" : "finished";
        """;

    public string? Address
    {
        get
        {
            try
            {
                return _core.Source;
            }
            catch (Exception ex) when (IsStopped(ex))
            {
                return null;
            }
        }
    }

    public async Task<SiteAnswer> OpenChatAsync(Uri address, CancellationToken cancel)
    {
        if (await LoadChatAsync(address, cancel) is { } problem)
        {
            return problem;
        }

        // The site first loads the address, and only then shows the front page instead of a chat that it cannot open. The
        // answer must stay the same for a while, so that a page that is still changing does not count.
        return Opened(await WaitAsync(PageScript, s => s is not ("no title" or "other page"), TimeSpan.FromSeconds(2), cancel));
    }

    public async Task<SiteAnswer> CheckDeletedAsync(Uri address, CancellationToken cancel)
    {
        if (await LoadChatAsync(address, cancel) is { } problem)
        {
            return problem;
        }

        // The title of a deleted chat can still be on screen at first, so seeing it is an answer only when time runs out.
        return Opened(await WaitAsync(
            PageScript, s => s is not ("no title" or "other page" or "chat"), TimeSpan.FromSeconds(2), cancel, GonePatience));
    }

    private static SiteAnswer Opened(string state) => state switch
    {
        "chat" => SiteAnswer.Ok,
        "front page" => SiteAnswer.ChatUnavailable,
        _ => Problem(state)
    };

    /// <summary>Loads the chat that the next steps are about, and returns null, or why that failed.</summary>
    private async Task<SiteAnswer?> LoadChatAsync(Uri address, CancellationToken cancel)
    {
        if (SiteUrls.ChatOrHome(address.AbsoluteUri) != address || address == SiteUrls.Home)
        {
            throw new ArgumentException("This is not the address of a chat.", nameof(address));
        }

        _chat = null;
        if (await LoadAsync(address, cancel) is { } problem)
        {
            return problem;
        }

        _chat = address;
        return null;
    }

    public async Task<ProjectSign> FindProjectAsync(CancellationToken cancel) => await OpenMenuAsync(cancel) switch
    {
        "project" => ProjectSign.InProject,
        "no project" => ProjectSign.NotInProject,
        _ => ProjectSign.Unclear
    };

    public async Task<SiteAnswer> OpenDeleteWindowAsync(CancellationToken cancel)
    {
        var state = await OpenMenuAsync(cancel);
        if (state == "no project")
        {
            state = await RunAsync(ChooseDeleteScript, cancel);
        }

        if (state != "done")
        {
            return Problem(state);
        }

        state = await WaitAsync(ReadWindowScript, IsWindowRead, TimeSpan.FromSeconds(1), cancel);
        return state is "ready" or "files" ? SiteAnswer.Ok : Problem(state);
    }

    public async Task<SiteAnswer> PrepareConfirmationAsync(CancellationToken cancel)
    {
        var state = await RunAsync(ReadWindowScript, cancel);
        if (state == "files")
        {
            state = await RunAsync(KeepFilesScript, cancel);
            if (state == "done")
            {
                state = await WaitAsync(ReadWindowScript, s => s != "files" && IsWindowRead(s), TimeSpan.FromSeconds(1), cancel);
            }
        }

        return state == "ready" ? SiteAnswer.Ok : Problem(state);
    }

    public async Task<SiteAnswer> ConfirmAsync(CancellationToken cancel)
    {
        var state = await RunAsync(ConfirmScript, cancel);
        if (state != "done")
        {
            return Problem(state);
        }

        // The window can close before the site has finished. Loading another page too early could cancel the deletion, so if
        // the chat stays on screen, the site gets the rest of the time to leave it by itself.
        var clock = Stopwatch.StartNew();
        state = await WaitAsync(IsFinishedScript, s => s != "window", TimeSpan.FromSeconds(3), cancel);
        if (state == "on chat")
        {
            state = await WaitAsync(
                IsFinishedScript, s => s is not ("on chat" or "window"), TimeSpan.FromSeconds(1), cancel, Patience - clock.Elapsed);
        }

        return state is "finished" or "on chat" ? SiteAnswer.Ok : Problem(state);
    }

    private static bool IsWindowRead(string state) => state is not ("no window" or "no button" or "not ready");

    /// <summary>Opens the menu of the chat if it is not open yet, and reads it.</summary>
    private async Task<string> OpenMenuAsync(CancellationToken cancel)
    {
        var state = await RunAsync(OpenMenuScript, cancel);
        return state == "done"
            ? await WaitAsync(ReadMenuScript, s => s is not ("no menu" or "no item"), TimeSpan.FromMilliseconds(750), cancel)
            : state;
    }

    /// <summary>Loads the address and returns null, or why that failed.</summary>
    private async Task<SiteAnswer?> LoadAsync(Uri address, CancellationToken cancel)
    {
        var loaded = new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>();
        ulong? id = null;
        try
        {
            _core.NavigationStarting += OnStarting;
            _core.NavigationCompleted += OnCompleted;
            _core.Navigate(address.AbsoluteUri);
            var result = await loaded.Task.WaitAsync(cancel);
            return result switch
            {
                { HttpStatusCode: 429 } => SiteAnswer.TooManyRequests,
                { HttpStatusCode: >= 500 } => SiteAnswer.UnfamiliarPage,
                { HttpStatusCode: 0, IsSuccess: false } => SiteAnswer.Offline,
                _ => null
            };
        }
        catch (Exception ex) when (IsStopped(ex))
        {
            return SiteAnswer.ViewerStopped;
        }
        finally
        {
            try
            {
                _core.NavigationStarting -= OnStarting;
                _core.NavigationCompleted -= OnCompleted;
            }
            catch (Exception ex) when (IsStopped(ex))
            {
                // There is nothing left to listen to.
            }
        }

        void OnStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (e.Uri == address.AbsoluteUri)
            {
                id ??= e.NavigationId;
            }
        }

        void OnCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.NavigationId == id)
            {
                loaded.TrySetResult(e);
            }
        }
    }

    /// <summary>
    /// Reads the page until the state is <paramref name="isAnswer">an answer</paramref> and has stayed the same for
    /// <paramref name="settled"/>. Returns the last state if that takes longer than <paramref name="patience"/>.
    /// </summary>
    private async Task<string> WaitAsync(
        string script, Func<string, bool> isAnswer, TimeSpan settled, CancellationToken cancel, TimeSpan? patience = null)
    {
        var limit = patience ?? Patience;
        var clock = Stopwatch.StartNew();
        var since = TimeSpan.Zero;
        string? last = null;
        while (true)
        {
            var state = await RunAsync(script, cancel);
            if (state != last)
            {
                (last, since) = (state, clock.Elapsed);
            }

            if (state == "stopped" || (isAnswer(state) && clock.Elapsed - since >= settled))
            {
                return state;
            }

            // An answer that came just in time may still settle.
            if (clock.Elapsed > (isAnswer(state) ? limit + settled : limit))
            {
                return isAnswer(state) ? "unfamiliar" : state;
            }

            await Task.Delay(Interval, cancel);
        }
    }

    private async Task<string> RunAsync(string script, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if (_stopped || _chat is null)
        {
            return "stopped";
        }

        try
        {
            // The sign-in pages are on another site.
            if (!SiteUrls.IsOfficialSite(_core.Source))
            {
                return "signed out";
            }

            var chat = _chat.Segments[^1];
            var answer = await _core.ExecuteScriptAsync($"(() => {{\n{Shared.Replace("<chat>", chat)}\n{script}\n}})()");
            return JsonSerializer.Deserialize<string>(answer) ?? "unfamiliar";
        }
        catch (Exception ex) when (IsStopped(ex))
        {
            return "stopped";
        }
    }

    // What the viewer throws if it was closed or its browser has ended.
    private static bool IsStopped(Exception ex) => ex is InvalidOperationException or COMException;

    private static SiteAnswer Problem(string state) => state switch
    {
        "no title" or "no menu" or "no item" or "no window" or "no button" or "not ready" => SiteAnswer.ControlMissing,
        "several" => SiteAnswer.ControlAmbiguous,
        "signed out" => SiteAnswer.SignedOut,
        "human" => SiteAnswer.HumanCheck,
        "busy" => SiteAnswer.TooManyRequests,
        "language" => SiteAnswer.UnfamiliarLanguage,
        "stopped" => SiteAnswer.ViewerStopped,
        _ => SiteAnswer.UnfamiliarPage
    };
}
