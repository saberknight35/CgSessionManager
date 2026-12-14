---
name: check
description: Build the solution, run the smoke tests and check for private files. Use before calling any code change done.
---
Run from the repository root and report real results:

1. `dotnet build ChatGPTSessionManager.slnx`: must finish with 0 errors and 0 warnings.
2. `dotnet run --project tests/SessionManager.Smoke -- samples/conversations.json`: must exit 0.
3. `git grep --untracked -nEi -f .claude/hooks/forbidden-apis.txt -- src tests`: must find nothing (exit 1), except `ExecuteScript` in `src/SessionManager.Windows/SiteDeleter.cs` (bulk delete).
4. `git status --short`: no exports, databases, CSVs, logs or browser profiles.

If `dotnet` is not found, use `C:\Program Files\dotnet\dotnet.exe`. If the solution does not exist yet (before T01), say so and stop. Fix failures caused by the current change; report any others.
