---
paths:
  - "src/SessionManager.Windows/**"
---
# WPF and WebView2
- Read spec sections 4 and 6 first.
- All viewers share one WebView2 environment, with its profile in `%LOCALAPPDATA%\ChatGPTSessionManager\WebView2Profile`.
- Set `AreHostObjectsAllowed` and `IsWebMessageEnabled` to false before the first navigation.
- The app only navigates to the site root or a generated chat URL. Never build a URL from unvalidated export text.
- Never show "connected" or "signed in"; the app cannot know that.
- Actions apply to visible checked rows only. Show how many checked rows are hidden.
- Keep import and database work off the UI thread. Handle a window closing while its viewer is still initializing, and a missing WebView2 Runtime.
- A successful build does not prove the UI works. Give the user the matching `Docs/TEST_PLAN.md` steps, and report them as untested until the user confirms. Do not sign in to any account.
