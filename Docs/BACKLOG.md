# Backlog

The real build status. Work top to bottom with `/next-task`.

- [x] **T01 Solution skeleton** (spec 3, 8). `ChatGPTSessionManager.slnx` with Core, Windows and Smoke projects, pinned packages, warnings as errors, VS Code launch/tasks.
  Done when: the solution builds, an empty window opens and the empty smoke runner exits 0.
- [x] **T09 Live ChatGPT viewer** (F07, F08; spec 4, 6; D6). Needs T01. Moved ahead of import. Sign in on the official site, shared persistent WebView2 profile, tabs, floating window, system browser, Ctrl+W. Includes the first feature to build (D7): a "Request export" button that opens the official site and shows the steps; the user does every click on the site.
  Done when: test plan manual step 5 passes, "Request export" opens the site with the steps visible, and a tab and a floating window share the same sign-in.
- [x] **T02 Parser and model** (F01, F05; spec 5; D2, D5). Needs T01. Conversation model, active-branch walk, membership inference, `samples/conversations.json`.
  Done when: the sample gives 5 total, 1 project, 3 standalone, 1 unknown, 0 archived; sibling branches are excluded; cycles and missing nodes give an unknown date; a custom GPT chat is standalone unless it has a project marker.
- [x] **T03 ZIP and split-file import** (F01; spec 5; D5). Needs T02. Numbered JSON files, duplicate resolution, skipped-record count.
  Done when: duplicates keep the most recent update and ties keep the first; corrupt JSON fails the whole import.
- [x] **T04 SQLite cache** (F09; spec 6). Needs T02. Atomic replacement and snapshot time.
  Done when: the roundtrip matches and a failed import leaves the previous snapshot intact.
- [x] **T05 Counts, filters and sorting** (F02, F03, F04; spec 4; D3, D4). Needs T02.
  Done when: the default order is Old chat, New chat, Unknown date; unknown dates are last in both directions; the cutoff is exclusive in local time; counts ignore filters.
- [x] **T06 Deletion review rules** (F10; spec 4; D2, D3, D4). Needs T05. D19, D20.
  Done when: only inferred-standalone, explicitly non-archived chats with a valid URL and a known date qualify.
- [x] **T07 CSV export** (F06; D21). Needs T05.
  Done when: quotes, commas, newlines and formula-like titles are written safely.
- [x] **T08 Manager window** (F02-F07, F10; spec 4). Needs T03, T04, T06, T07, T09. Import, counts, filters, list, preview, selection, read-only review. Open a listed chat in the T09 viewer, focusing its tab if already open. The import result shows how many files were read and how many records were skipped, and warns about missing parts (D5, D15, D17). The review shows why a selected chat does not qualify (D20).
  Done when: test plan manual steps 1-4 and 6 pass.
- [x] **T12 Local "I deleted this" mark and snapshot age** (D8, D9, D25-D29). Needs T08. Marking hides a chat from the list, can be undone and survives a restart. If a later import still contains the chat, it returns to the list with a label. The header shows how long ago the export was imported, next to "Request export". Keep the marks in their own file: every import replaces the whole `SnapshotStore` file.
  Done when: marking, undo, restart and the labelled return after a new import are covered by smoke assertions, and the import age is shown.
- [ ] **T10 Real-export check and hardening** (F01; test plan 7-8). Needs T12. The user put Q1 off on 2026-12-14, so it stays a limitation to write down. The user runs the import; the agent never reads the export.
  Done so far: the user imported a real export (no record was skipped) and the project status was fixed for its format; see "Findings from a real export" in `DECISIONS.md`. A field that occurs twice in one chat counts as unknown, and a chat whose ID is in doubt is skipped. The title search matches accented letters and spaces however they are encoded. Test plan step 8 passed on 2026-12-14 with synthetic data. The limitations are in the README.
  Still open, only for the user: step 7, which includes checking about 10 "No project" chats on the site. Do not trust the review list before that.
  Done when: test plan manual steps 7-8 are done and limitations are written down.
- [ ] **T13 Bulk delete from the deletion review** (F12; D31-D37; `BULK_DELETE_SPEC.md`). Needs T08, T12. Approved by the user on 2026-12-15. Built in the parts of section 10:
  - [x] **T13a** The run with a fake site, the log, the setting, kept copies and the red marks in the list and the review (UI untested by the user). The app cannot delete anything yet: no part of it uses the run.
  - [x] **T13b** The check of the page structure, run by the user on disposable chats (`--site-check`). The result is in section 8. The tool reads the page with a fixed script in `SiteDeleter.cs`, clicks nothing, and leaves out messages, titles and names.
  - [ ] **T13c** `SiteDeleter`, the check boxes and the setting in the review, the confirmation, the progress bar and the result. At the next start, show the chats that `DeletionLog.Recover` returns. Update the texts that say the app never deletes anything. Built. The user deleted single chats with it; a run of 192 stopped at the first chat as "Unclear" and was corrected, but the correction is tested only against a local imitation of the site. The pause between chats (D38) and "Clear saved data" (D39) are built; the user has not tested them yet. It works only with `--data-folder` until test plan step 10 passes; then remove that limit (`AppFolder.IsTest` in `ReviewPage`), update the README and delete the tool of T13b.
  Done when: the acceptance list in section 10 of that file passes.
- [x] **T11 CI and docs** (spec 8; D30). Needs T01. GitHub Actions Windows build and smoke run; update outdated status text in the README, spec and test plan.

Later: F13 (dockable tabs, MVVM), F14 (packaging, audit log).
Wanted but blocked: F11 (live chat list, D6). No official API for personal accounts was found on 2026-12-08.
Not planned: the archive and move parts of F12. Its delete part is T13.
