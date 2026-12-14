# Test plan

Status: source written; no .NET compiler or Windows GUI runtime available in authoring environment. CI configured but has not run. Smoke runner is a console project with deterministic assertions and nonzero exit on failure.

## Automated
`dotnet run --project tests/SessionManager.Smoke -- samples/conversations.json`
- Five synthetic records: two dated standalone, one undated standalone, one project, one unknown.
- Confirm project/unknown exclusion, ascending active branch timestamp, sibling exclusion, unknown date last, review eligibility and SQLite roundtrip.
- Confirm that an "I deleted this" mark hides a chat, can be undone and survives a restart, that the chat comes back with a label after a later import, and the text for the import age.

## Manual acceptance (Windows)
To test apart from your own chats and sign-in, start the app with `--data-folder <full path of a test folder>`.

1. Build solution and open main window; verify no XAML exceptions.
2. Import sample and confirm counts 5/1/3/1/0. Expected standalone order: Old chat, New chat, Unknown date. Switch all/project/unknown and newest first. Test exclusive cutoff, search and archived filter.
3. Single-click preview; select and change filter; verify visible-only actions and hidden selection indicator. Review includes eligible selected rows only. Export metadata and verify CSV quoting.
4. Restart app and confirm snapshot persisted. Invalid import must not replace valid cache. Test ZIP with multiple numbered files, missing IDs, missing node, cyclic mapping, corrupted JSON, very large real export.
5. Open account; check official sign-in and MFA, confirm WebView2 compatibility for user's login method. Do not bypass provider blocks. Restart; check persistence manually. Verify official logout and account isolation.
6. Use real imported conversation after verifying account ownership. Open tab and floating window, confirm shared profile. Check navigation, attachments, continued conversation, close/reopen, external browser fallback. No account mutation from app controls.
7. Review standalone and project chats; confirm project excluded and no delete occurs. Verify local snapshot remains unchanged when viewing site. Manually delete only disposable test chat through official UI if desired; refresh via a new export.
8. Test shutdown during import, rapid close during viewer initialization, multiple windows, network failures, missing WebView2 Runtime, malformed dates. Document observed limitations before production use.
9. Select a chat and choose "I deleted this"; it leaves the list. Set "Marked as deleted" to "Only marked", restart the app, and undo the mark there. Mark a chat in the deletion review; it leaves the review at once, appears in the list if that shows "Only marked", and nothing changes in the account. Import an export that still contains a marked chat; it comes back with a label in the list and in the review. The age of the last import is shown next to "Request export".
