# Bulk delete specification (T13)

**Status: approved by the user on 2026-12-15.** [BACKLOG.md](BACKLOG.md) says what is built. Covers D31-D36 in [DECISIONS.md](DECISIONS.md). Where this file differs from [SPECIFICATION.md](SPECIFICATION.md), this file applies, but only to bulk delete.

## 1. Goal
The user picks chats in the deletion review, confirms once, and the app deletes them one by one through the menus of the official ChatGPT site. If the site does not look or react as expected, the app stops.

## 2. Why through the site
Checked on 2026-12-15:
- No official API for deleting the chats of a personal ChatGPT account was found. The documented `DELETE /v1/conversations/{id}` deletes conversation objects of the API, and its page does not mention ChatGPT chats.
- The [help page](https://help.openai.com/en/articles/8809935-deleting-and-archiving-chats-in-chatgpt) describes deleting one chat or all chats, not a selection. "Delete all" can include chats in projects.
- A deleted chat cannot be restored, not even by OpenAI Support.
- The [terms of use](https://openai.com/policies/row-terms-of-use/) (effective 2026-01-01) do not mention automated deletion. They forbid extracting data automatically and getting around limits or protective measures, and OpenAI can suspend accounts. **A risk for the account remains.**

## 3. What the user sees

### Deletion review
- Every candidate has a check box. All start unchecked. **Select all** and **Clear** are above the list.
- Chats that do not qualify have no check box and can never be deleted by the app.
- **Maximum per run** is a setting on this page. It starts at 5, accepts 1 to 500 and is remembered.
- **Delete selected chats (N)** is disabled if nothing is checked or if N is above the maximum. The text next to it says why.
- "I deleted this" stays, for chats that the user deletes by hand.

### Confirmation
The dialog shows the number of chats, all titles with their last message dates, and the age of the import. It says that:
- deleted chats cannot be restored;
- a chat continued after the export looks older here than it is, and will also be deleted;
- the app controls the site during the run.

The user types the number of chats to enable **Delete**. **Cancel** is the default button.

### During the run
- The site is visible in its own tab. It ignores the user's mouse and keyboard, so that a click cannot change what is being deleted.
- A bar shows "7 of 25", the current title and **Stop**. Stop takes effect at once, unless a deletion was already confirmed on the site. If a deletion was already confirmed on the site, the app first checks its result.
- Import, marking and a second run are disabled. Closing the app asks first, then works like Stop.

### Result
One row per chat, with one of these results:

| Result | Meaning | Run |
|---|---|---|
| Deleted | The app checked that the site no longer opens the chat | Goes on |
| Skipped | The chat is in a project, or the site can no longer open it | Goes on |
| Unclear | Delete was confirmed, but the result could not be checked | Stops |
| Failed | Something was not as expected before the deletion was confirmed | Stops |
| Not started | The run stopped earlier | - |

Only "Deleted" marks the chat in the app, in red (D33). An unclear chat is never retried automatically; the user checks it on the site.

### Deleted chats in the app
- A deleted chat stays in the review and in the main list, with the word "Deleted" in red. It can be read, but not checked or opened on the site.
- The filter "Marked as deleted" gets three choices: show all (default), hide, only marked.
- The app keeps its copy of the chat after later imports (D36). The totals above the list still count only the last import.
- What a later import means for a chat (D35):

| Chat | The import contains it | The import does not contain it |
|---|---|---|
| Deleted by the app | Red "Deleted", never a candidate | Red "Deleted", from the kept copy |
| Marked with "I deleted this" | Red "Marked as deleted, still in this export", can be a candidate | Red "Deleted", from the kept copy |

- A mark can be undone only for a chat that was marked by hand and is in the last import.

## 4. Steps for each chat
1. Check again that the chat is a candidate and not marked as deleted.
2. Open the address made by `SiteUrls.ForChat`.
3. Wait until the page is ready. Check that the user is signed in and that the address has **exactly this chat ID**.
4. Check that the chat is not in a project. If the page does not make this clear, stop.
5. Open the menu of this chat and choose Delete.
6. Check that the confirmation window is open. If it offers "Also delete files uploaded or created in this chat", clear that choice and check that it is cleared (D37). If it does not offer this, go on.
7. Check the chat ID in the address again. Write "about to delete" to the log.
8. Confirm, once.
9. Open the chat's address again. The result is "Deleted" only if the user is still signed in and the site shows that the chat is not available.
10. Write the result to the log, save the mark, wait 3 seconds and go on.

## 5. Detecting that the site changed
- Every step defines what must be on the page before and after it. A button must match **exactly once**: none or several means stop. The app never picks the closest match and never clicks at a screen position.
- Every step has a time limit of 20 seconds. Before the confirmation, running out of time gives "Failed"; after it, "Unclear".
- The app also stops for a sign-in page, a captcha or other check, a message about too many requests, an unfamiliar window, an unfamiliar site language, no network, or a viewer that stopped.
- The message names the step, for example: "The site may have changed: the Delete button was not found. Nothing was deleted for this chat."
- The app does not solve checks, wait out limits and retry, or hide that it is automated.

## 6. Limits that stay
- No access to cookies, tokens or site storage, no private endpoints, no interception of traffic, no host objects and no web-message bridge.
- No automatic archive or move, and no use of "Delete all".
- The app reads only what the steps need: whether the expected controls are there and which state they have. It does not read messages from the page.
- A run starts only from the confirmation dialog: never on a schedule, at startup or from the command line.

### Rule changes
The first two were made when the user approved this file. The last one follows when the app can really delete (T13c).
- `CLAUDE.md`: allow automated deletion and control of the site for this feature only.
- `.claude/hooks/guard-code.ps1` and `.githooks/pre-commit`: allow `ExecuteScript` in **one** file, `SiteDeleter.cs`. Everything else stays blocked everywhere.
- `SPECIFICATION.md` (F10, F12, sections 3, 4 and 7), the README and the texts in the app that say it never deletes anything.

## 7. Design
- **Core**: the run itself, as a sequence of steps behind an interface for the site. It decides on every result and stop, so that smoke tests can cover it with a fake site.
- **Windows**: `SiteDeleter.cs` carries out single steps with fixed scripts. A script returns one of a fixed set of answers. The only value put into a script is a chat ID that `SiteUrls.ForChat` accepts.
- **Log**: `Database\deletion-log.jsonl` with the time, chat ID, title and result, written to disk before and after each confirmation. If the app stopped in between, the next start shows that chat as "Unclear". If the log or the mark cannot be saved, the run stops.
- **Marks and copies**: the marks file records whether the app checked the deletion. Marks in the current format must be read and kept. Copies of deleted chats are in their own file, because an import replaces the whole chat list. The copy is saved before the deletion is confirmed on the site.
- Only one run at a time, also if the app is open twice.

## 8. Not known yet
These must be found out with disposable chats before the feature is enabled for other chats:
- **How to recognize the controls.** The page structure is undocumented and the agent does not sign in. The first step is a check, run by the user, that reports only the names and states of controls, never chat text.
- **Whether the site reveals that a chat is in a project.** The expectation is an address with `/g/g-p-...`. If no reliable sign is found, the feature is not enabled.
- **What the site shows for a deleted chat**, and how that differs from a signed-out user or a network error.

## 9. Known limits
- The app cannot see that a chat was continued after the export. The kept copy does not have those newer messages.
- The kept copies are plain text without encryption, and pictures and files are not in them. They cannot be put back into ChatGPT.
- Files that were only in the chat, and not saved in Library or Space, may be lost with it. OpenAI's help pages do not say what happens to them.
- The feature can break whenever OpenAI changes the site. It then stops until it is fixed.
- A run takes time. The estimate is 10 to 20 seconds per chat, not measured.

## 10. Build order and acceptance
1. **T13a** Core run, log, setting, kept copies, red marks and smoke tests with a fake site.
2. **T13b** The check of the page structure, run by the user on disposable chats.
3. **T13c** `SiteDeleter`, the confirmation, the progress bar and the result.

Smoke assertions: wrong chat ID, project chat, missing button, two matching buttons, sign-out halfway, time running out before and after confirmation, Stop, a log that cannot be written, a restart after a crash, the maximum, and all four cases of the table for later imports. In every case, no other chat is deleted and the result is right.

By hand, in a separate `--data-folder` with a small import file made for disposable chats, so that no new export is needed:
- Three standalone chats are deleted; a chat in a project is skipped.
- Stop after the first of three leaves the other two in the account.
- Signing out or disconnecting the network during a run stops it.

The first run on real chats uses a maximum of 5, and the user checks the results on the site.
