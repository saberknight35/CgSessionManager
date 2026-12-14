# Test plan

The smoke runner is a console project with deterministic assertions and a nonzero exit on failure. GitHub Actions builds the solution and runs it on Windows (`.github/workflows/ci.yml`). The manual steps are only done by hand; `BACKLOG.md` says which tasks still wait for them.

## Automated
`dotnet run --project tests/SessionManager.Smoke -- samples/conversations.json`
- Five synthetic records: two dated standalone, one undated standalone, one project, one unknown.
- Confirm project/unknown exclusion, ascending active branch timestamp, sibling exclusion, unknown date last, review eligibility and SQLite roundtrip.
- Run bulk delete against a fake site: every result, every reason to stop, the log after a crash, the kept copies and the maximum. The fake site proves the decisions of the app, not that the real site behaves this way.
- Confirm that an "I deleted this" mark shows a chat as deleted, can be undone and survives a restart, that the chat comes back with a label after a later import, and the text for the import age.

## Manual acceptance (Windows)
To test apart from your own chats and sign-in, start the app with `--data-folder <full path of a test folder>`.

1. Build solution and open main window; verify no XAML exceptions.
2. Import sample and confirm counts 5/1/3/1/0. Expected standalone order: Old chat, New chat, Unknown date. Switch all/project/unknown and newest first. Test exclusive cutoff, search and archived filter.
3. Single-click preview; select and change filter; verify visible-only actions and hidden selection indicator. Review includes eligible selected rows only. Export metadata and verify CSV quoting.
4. Restart app and confirm snapshot persisted. Invalid import must not replace valid cache. Test ZIP with multiple numbered files, missing IDs, missing node, cyclic mapping, corrupted JSON, very large real export.
5. Choose "Open ChatGPT"; check official sign-in and MFA, confirm WebView2 compatibility for user's login method. Do not bypass provider blocks. Restart; check persistence manually. Verify official logout and account isolation.
6. Use real imported conversation after verifying account ownership. Open tab and floating window, confirm shared profile. Check navigation, attachments, continued conversation, close/reopen, external browser fallback. No account mutation from app controls.
7. Review standalone and project chats; confirm project excluded and no delete occurs. Verify local snapshot remains unchanged when viewing site. Manually delete only disposable test chat through official UI if desired; refresh via a new export.
8. Test shutdown during import, rapid close during viewer initialization, multiple windows, network failures, missing WebView2 Runtime, malformed dates. Document observed limitations in the README before production use. To test without a network or without the WebView2 Runtime, start the app with `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--proxy-server=127.0.0.1:9` or with `WEBVIEW2_BROWSER_EXECUTABLE_FOLDER` set to an empty folder. WebView2 ignores both if the app runs as administrator.
9. Select a chat and choose "I deleted this"; it stays in the list with "Deleted" in red and cannot be checked or opened. Try the three choices of "Marked as deleted", restart the app, and undo the mark. Mark a chat in the deletion review; it stays there in red, and nothing changes in the account. Import an export that still contains a marked chat; it has the label "Marked as deleted, still in this export" in the list and in the review. Import an export without a marked chat; the chat stays in the list as "Deleted" and can still be read. The age of the last import is shown next to "Request export".
10. Bulk delete, only with disposable chats: four without a project and one in a project, with ChatGPT in English.
    - Run `powershell -ExecutionPolicy Bypass -File tools/New-TestImport.ps1` and paste the links of the chats. It makes an import file in a test folder and shows how to start the app with it. Import that file and sign in with "Open ChatGPT", because the test folder has its own sign-in.
    - Check all chats and choose "Review deletion candidates". Check one chat without a project and delete it. The result is "Deleted", the chat is red in the list and the review, and it is gone on the site.
    - Delete one more and the chat in the project in one run. The first is "Deleted", the second "Skipped" and still on the site.
    - Delete the last two and choose Stop while the first is open. No chat after that one is deleted. During the run, clicks and keys do nothing on the site.
    - Sign out on the site and try again with a chat that is left. The run stops with "Nobody is signed in on the site", or with another reason, and deletes nothing.
    - Start the app again. The results are still there, and nothing is reported as unclear.
    - Between two chats, the page says how long it waits, and Stop works during the pause. The number of seconds is remembered.
11. In a test folder, choose "Clear saved data". "No" changes nothing. "Yes" shows the first page again, also after a restart, and you are still signed in on the site. Import the same export: no chat is red.
