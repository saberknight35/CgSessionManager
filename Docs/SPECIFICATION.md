# Technical specification

This is the original v0.2 specification. [DECISIONS.md](DECISIONS.md) overrides it where they differ, and so does [BULK_DELETE_SPEC.md](BULK_DELETE_SPEC.md) for bulk delete: sections 3, 4 and 7 rule out scripts and automated deletion, and that file is the one exception. The statuses in section 2 are from 2026-12-14; [BACKLOG.md](BACKLOG.md) has the current ones. "Built" means that the code is written and the smoke test passes. The backlog says what still needs testing by hand.

## 1. Objective and scope
Build a personal Windows app with searchable inventory of ChatGPT conversations, prioritizing old standalone chats for manual cleanup. Preserve manager state when viewing a conversation. No account credentials in application code. Browser viewer is live in the sense that it opens the actual site; inventory is an explicitly dated export snapshot, not live account metadata.

## 2. Requirements / implementation status
| ID | Requirement | Status |
|---|---|---|
| F01 | Import official ZIP/JSON, including numbered conversation JSON files | Built; a real export was imported |
| F02 | Count total, project, standalone, unknown, archived | Built; inference only |
| F03 | Filter title, project, archived, last chat before date | Built |
| F04 | Last user/assistant message ascending by default, descending option | Built; unknown last |
| F05 | Preview imported active branch; show created and updated separately | Built; plain text only |
| F06 | Multi-select; export visible selected metadata CSV | Built |
| F07 | Dedicated tab, duplicate tab focus, floating window, external browser | Built |
| F08 | User sign-in on official site; shared persistent profile | Built; the sign-in survives a restart |
| F09 | SQLite cache, atomic replacement | Built |
| F10 | Review deletion candidates; no mutation except by F12 | Built; not to be trusted until some "No project" chats are checked on the site |
| F11 | Live inventory, project enumeration/verification | Blocked: no documented supported personal-history API identified |
| F12 | Bulk account delete/archive/move | Delete is being tested, see [BULK_DELETE_SPEC.md](BULK_DELETE_SPEC.md); archive and move are not planned |
| F13 | Dock/drag/detach tabs, per-tab close buttons, MVVM | Backlog; separate window and active-tab close available now |
| F14 | Executable distribution, structured audit logging | Backlog |

## 3. Architecture
.NET 10 LTS, WPF, WebView2 Evergreen, SQLite via Microsoft.Data.Sqlite. UI code-behind for starter; domain filtering/import/persistence separate in SessionManager.Core. Full MVVM and DI deferred. Projects: Core (portable), Windows (WPF), Smoke (console). No Python, Playwright, hidden service APIs, injected scripts, cookie extraction or background scanner.

Flow: official export -> local parser -> transaction -> SQLite -> filters + preview; user Open -> browser tab -> official website. No automatic bridge from embedded site to local data. Account identity and dataset ownership must be confirmed manually; app cannot verify they match.

## 4. UI behavior
- Header: Account / Sign in, Import export, Close active tab. Account is not a verified connection indicator.
- Manager stays open. Counts reflect full snapshot, not filters. Default No project (inferred), oldest first, archived excluded. Unknown date sorts last in both directions. Before date exclusive, using Windows local date.
- Single click: plain-text preview. Double click/Open: embedded tab. New window: modeless window sharing browser profile; no drag-detach. Browser: default system browser. Ctrl+W attempts to close active tab when WPF receives keyboard event; embedded content may consume it. Active-tab close button available.
- Selection persists during filter changes; actions use only visible checked rows. Hidden selection count disclosed. Clear selection clears all.
- Deletion review: read-only list of selected inferred-standalone, explicitly non-archived, valid URL and known timestamp. Verify account, project membership and conversation before acting in official UI. No automated deletion even after review.

## 5. Model and date semantics
ID string primary key; title; membership enum (unknown / standalone inferred / project inferred); optional project ID; nullable created/updated/last-message timestamps; nullable archived flag; message count; plain-text active branch transcript. Snapshot import time UTC, display local. Last-message timestamp is max visible user/assistant create_time along current_node parent chain, not update_time. Missing current_node, cycles, missing nodes or missing visible timestamp yields unknown. Hidden messages and inactive branches excluded. Non-text content placeholder; tool events excluded. Count may differ from website. Project heuristic: explicit project_id or g-p- gizmo ID -> inferred project; explicit null association with no conflicting metadata -> inferred standalone; missing or ambiguous -> unknown. Export schema unofficial; never treat inferred status as authoritative. Project names not extracted. Duplicate IDs across split files resolve by most recent update (then last-message fallback); ties keep first. JSON parsed in memory per shard; large exports may need streaming and cancellation later.

## 6. Storage and security
SQLite stores each conversation as JSON payload and snapshot timestamp in a transaction. Cache, not account backup/restore. Plaintext content local, no account mutation. WebView2 uses dedicated local profile and disables host objects and web-message bridge. Only initial known HTTPS site/chat URIs generated; subsequent navigation handled by site/browser for authentication. Verify destinations and do not enter credentials on suspicious pages. External browser fallback does not share session. No custom OAuth client or bypass of identity-provider restrictions.

## 7. Integration constraints and future decision gate
OpenAI consumer Terms of Use restrict automatic/programmatic extraction of data or output: https://openai.com/policies/terms-of-use/. A supported personal conversation-list/project-management API has not been identified. Do not assume API access, inject scripts to collect data, use private endpoints, extract browser credentials, or bypass auth restrictions. If an officially supported mechanism becomes available, document scopes, authorization, pagination, rate limits and error handling, verify complete inventory and project membership, then implement read-only adapter. Until then use official export and manual official UI. No destructive integration without supported interface, verified target identity, current project membership, explicit confirmation, serial operations, stop-on-error and auditable outcomes. Backup cannot restore deleted server sessions.

## 8. Build / deployment
Windows .NET 10 SDK and WebView2 Runtime required; VS Code C# extension and launch/tasks. Dependencies pinned to known published versions (review before release). GitHub Actions Windows build and synthetic smoke test; no secrets required. No license selected. Release packaging planned via `dotnet publish src/SessionManager.Windows -c Release -r win-x64 --self-contained true`; runtime separately required. Validate in a fresh Windows VM before release.

## 9. References
- https://learn.microsoft.com/microsoft-edge/webview2/
- https://learn.microsoft.com/microsoft-edge/webview2/concepts/user-data-folder
- https://help.openai.com/en/articles/7260999-how-do-i-export-my-chatgpt-history-and-data
- https://openai.com/policies/terms-of-use/
