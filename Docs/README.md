# ChatGPT Session Manager — v0.2 developer preview

Unofficial personal Windows desktop utility for reviewing old ChatGPT conversations. Not affiliated with OpenAI. Combines a local data-export inventory with an embedded browser that opens the real ChatGPT website on user request. It does **not** automatically synchronize or delete account conversations.

## Run on Windows

Prerequisites: supported Windows 10/11, .NET 10 SDK, Microsoft Edge WebView2 Evergreen Runtime, VS Code and C# extension. VS Code does not supply a WPF visual designer; edit XAML directly.

```powershell
code .
dotnet restore ChatGPTSessionManager.slnx
dotnet build ChatGPTSessionManager.slnx
dotnet run --project src/SessionManager.Windows
dotnet run --project tests/SessionManager.Smoke -- samples/conversations.json
```

Or use F5 with the included launch configuration. Import the **synthetic** `samples/conversations.json` for a first test. Sample IDs are fictitious and cannot open actual conversations. Import replaces the local cache transactionally. Imported text is stored unencrypted locally.

## Account and viewer

Click **Open account / Sign in**. The official site opens inside WebView2; sign in manually if supported. The app never asks for your password, reads cookies or extracts tokens. Viewer tabs and floating windows share one WebView2 profile. Authentication compatibility and persistence are NOT yet verified. Some identity providers reject embedded webviews; use the system browser for manual operations if that happens. External browser sessions do not automatically transfer to the embedded profile. Use the site's own account/logout menu. Closing a tab does not sign out or delete a conversation. Successful navigation does not establish authenticated status.

Single click a row to preview imported plain text. Double click or Open to use a dedicated embedded tab with the real website; New window opens a modeless WPF window; Browser opens the system browser. Repeated Open focuses the existing tab. The official page may include its own sidebar. Continuing a conversation inside the viewer depends on website compatibility. Select visible rows and click Review deletion candidates to review; no automatic delete, archive, move or scraping is implemented. Perform these actions manually through official UI. Import a new export to refresh the inventory.

## Privacy and source control

Local state: `%LOCALAPPDATA%\ChatGPTSessionManager\Database\sessions.db` and `WebView2Profile\`. Neither is stored in the repository. SQLite is plaintext, including imported message content. Keep it private and use Windows disk encryption as appropriate. Close application before manually removing local data. No application telemetry implemented. Never commit real exports, screenshots containing secrets, browser profiles, cookies, tokens, logs or CSVs. `.gitignore` is a guard, not a guarantee. Inspect staged files before committing.

## GitHub

Create an empty private repository on GitHub (no initial README/license), then:

```powershell
git init -b main
git add .
git status --short
git commit -m "Initial WPF session manager developer preview"
git remote add origin https://github.com/YOUR-USERNAME/YOUR-REPO.git
git push -u origin main
```

The included Windows GitHub Actions workflow builds and runs smoke tests, not interactive WPF tests. No workflow has run yet. No repo has been created or pushed. Choose a license before public distribution.

## Status

See [technical specification](docs/SPECIFICATION.md) and [test plan](docs/TEST_PLAN.md). Package references are pinned; review dependency security updates before publishing. Authored on Linux without .NET SDK or Windows runtime: static validation only, no compilation or UI execution claimed.
