# ChatGPT Session Manager

Personal Windows desktop app (WPF, .NET 10) to find old ChatGPT conversations from an official data export and review them for **manual** cleanup. It never deletes or changes anything in the account.

## Where things are written down
- `Docs/SPECIFICATION.md`: requirements F01-F14. Its "Implemented" statuses describe a lost v0.2 source. **The app is being built from scratch**; real progress is in `Docs/BACKLOG.md`.
- `Docs/DECISIONS.md`: the user's answers to gaps in the spec, and questions still open. Decisions override the spec.
- `Docs/TEST_PLAN.md`: smoke assertions and the manual acceptance list.

## Working with the user
- Never guess when the spec is unclear. Ask, then record the answer in `Docs/DECISIONS.md`.
- Ask in plain Indonesian, describing what the user would see in the app. Avoid field names and jargon.
- Repository files, code and UI text are in English.

## Hard limits
- No cookie or token access, script injection, host objects, web-message bridge, traffic interception, browser automation or private ChatGPT endpoints. `.claude/hooks/forbidden-apis.txt` lists the blocked APIs. If a guard blocks you, stop and ask; do not rephrase the code, edit the list or use `--no-verify`.
- No automated delete, archive or move, even behind a confirmation.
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
