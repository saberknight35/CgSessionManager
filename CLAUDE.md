# ChatGPT Session Manager

Personal Windows desktop app (WPF, .NET 10) to find old ChatGPT conversations from an official data export and review them for cleanup. Bulk delete of chosen chats is built but still being tested (T13); until that passes, it works only with `--data-folder`.

## Where things are written down
- `Docs/SPECIFICATION.md`: requirements F01-F14, written for a lost v0.2 source. **The app was built from scratch**; real progress is in `Docs/BACKLOG.md`.
- `Docs/DECISIONS.md`: the user's answers to gaps in the spec, and questions still open. Decisions override the spec.
- `Docs/BULK_DELETE_SPEC.md`: bulk delete, approved by the user on 2026-12-15. It is the only exception to the hard limits below.
- `Docs/TEST_PLAN.md`: smoke assertions and the manual acceptance list.

## Working with the user
- Never guess when the spec is unclear. Ask, then record the answer in `Docs/DECISIONS.md`.
- Ask in plain Indonesian, describing what the user would see in the app. Avoid field names and jargon.
- Repository files, code and UI text are in English.

## Hard limits
- No cookie or token access, script injection, host objects, web-message bridge, traffic interception, browser automation or private ChatGPT endpoints. `.claude/hooks/forbidden-apis.txt` lists the blocked APIs. If a guard blocks you, stop and ask; do not rephrase the code, edit the list or use `--no-verify`.
- **Exception for bulk delete only** (D31): after the user's confirmation, the app may delete the chosen chats one by one by controlling the official site. `ExecuteScript` is allowed only in `src/SessionManager.Windows/SiteDeleter.cs`, and only as `Docs/BULK_DELETE_SPEC.md` describes. Nothing else on the list is allowed there.
- No other automated delete, and no automated archive or move, even behind a confirmation.
- Never read `%LOCALAPPDATA%\ChatGPTSessionManager` or a real export. Tests use synthetic data and temp folders only.
- Project/standalone status is inferred. UI text must say so.

## Layout (from spec section 3)
- `src/SessionManager.Core`: import, filtering, persistence. Portable, no WPF.
- `src/SessionManager.Windows`: WPF and WebView2, code-behind. MVVM and DI are backlog (F13).
- `tests/SessionManager.Smoke`: console assertions, nonzero exit on failure.
- `samples/conversations.json`: five synthetic records.

## Commands
```
dotnet build ChatGPTSessionManager.slnx
dotnet run --project tests/SessionManager.Smoke -- samples/conversations.json
dotnet run --project src/SessionManager.Windows
```
`/next-task` builds the next backlog item. `/check` builds, tests and checks for private files.

New clone: run `git config core.hooksPath .githooks` once.
