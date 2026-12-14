using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>
/// The only place that may run scripts on the official site (D31, Docs/BULK_DELETE_SPEC.md section 6). The scripts are fixed
/// and read no cookies, tokens, site storage or messages. For now it can only describe the controls on the page: it clicks
/// nothing and deletes nothing.
/// </summary>
internal sealed class SiteDeleter(CoreWebView2 core)
{
    /// <summary>
    /// Lists the buttons, menus and windows that are visible, with their names and states. Titles of chats, names of projects
    /// and everything the script does not know to be part of the site are replaced or left out. Labels in the sidebar, where
    /// the name of the user is, are never read into the result.
    /// </summary>
    private const string DescribeScript = """
        (() => {
          const clean = s => (s || "").replace(/\s+/g, " ").trim();
          const visible = e => {
            const box = e.getBoundingClientRect();
            return box.width > 0 && box.height > 0 && getComputedStyle(e).visibility !== "hidden";
          };

          // What the user wrote can turn up in the name of a control. It is found through the links to chats and projects.
          const secrets = new Set();
          const addSecret = s => {
            const text = clean(s);
            for (const part of [text, ...text.split(" - "), ...text.split(" | ")]) {
              if (part.length > 1 && part !== "ChatGPT") secrets.add(part);
            }
          };
          addSecret(document.title);
          for (const a of document.querySelectorAll('a[href*="/c/"], a[href*="/g/"]')) {
            addSecret(a.innerText);
            addSecret(a.getAttribute("aria-label"));
            addSecret(a.getAttribute("title"));
          }
          const ordered = [...secrets].sort((a, b) => b.length - a.length);
          const masked = s => s
            .replace(/[0-9a-f]{8}-[0-9a-f-]{20,}/gi, "<id>")
            .replace(/g-p-[\w-]+/g, "<project>")
            .replace(/\d{4,}/g, "<number>");
          const safe = s => {
            let text = clean(s);
            for (const secret of ordered) {
              for (let at; (at = text.toLowerCase().indexOf(secret.toLowerCase())) >= 0;) {
                text = text.slice(0, at) + "\u0001" + text.slice(at + secret.length);
              }
            }
            text = masked(text.replace(/\u0001/g, "<title>"));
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

          const overlay = '[role="dialog"], [role="alertdialog"], [role="menu"]';
          const written = 'article, [data-message-author-role], [data-testid^="conversation-turn"], form, textarea, [contenteditable]';
          const zoneOf = e =>
            e.closest('[role="dialog"], [role="alertdialog"]') ? "window"
            : e.closest('[role="menu"]') ? "menu"
            : e.closest('nav, aside, [id*="sidebar"], [id="history"]') ? "sidebar"
            : e.closest('header, [id="page-header"]') ? "header"
            : "page";
          const lines = new Map();
          const add = line => lines.set(line, (lines.get(line) || 0) + 1);

          const controls = 'button, [role="button"], [role="menuitem"], [role="checkbox"], [role="switch"], '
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
            } else if (zone === "window" || zone === "menu" || zone === "header" || role === "alert") {
              const label = e.labels?.[0] ?? (e.type === "checkbox" || role === "checkbox" ? e.closest("label") : null);
              fact("text", JSON.stringify(safe((label ?? e).innerText)).replace('""', ""));
            }
            add(facts.join(" "));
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
        SiteUrls.IsOfficialSite(core.Source)
            ? JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync(DescribeScript)) ?? "The page gave no answer."
            : "This is not a page of ChatGPT, so nothing was read.";
}
