# Decisions

These override `SPECIFICATION.md` where they differ.

## Confirmed by the user (2026-12-08)
| ID | Decision |
|---|---|
| D1 | Build from scratch. The v0.2 source described in the spec is not used. |
| D2 | Chats with a custom GPT (gizmo ID `g-...`, not `g-p-...`) count as **inferred standalone** and can be deletion candidates. Any project marker on the same chat still makes it a project chat. |
| D3 | If the export does not say whether a chat is archived, **show** it in the default list. It can never be a deletion candidate. |
| D4 | With the "last chat before" filter on, chats with an unknown date **stay visible, sorted last**. They can never be deletion candidates. |
| D5 | Records that cannot be read (for example, no ID) are **skipped and counted** in the import result. Corrupt JSON, or no valid record at all, fails the import and keeps the old cache. |
| D6 | The user wants both a live ChatGPT viewer inside the app and a chat list that stays in sync with the account without importing. The viewer is built first, before import. The live list (F11) stays blocked: a web check on 2026-12-08 found no official API for personal accounts. |
| D7 | Requesting an export is the first feature built after the skeleton, because OpenAI says an export can take up to 7 days and a settings export link expires after 24 hours (help page checked 2026-12-08). The app only opens the official site and shows the steps; it never clicks or downloads by itself. |
| D8 | Add an "I deleted this" button for chats the user already deleted on the official site. It changes only local data, never the account. Also show the age of the data, counted from the import time because the export time is not known for certain. |
| D9 | If a chat marked "I deleted this" is still in a later import, it **comes back in the list with a visible label** saying it was marked as deleted but is still in this export. (Answers Q5.) |
| D10 | The app starts on a **home page** with "Open ChatGPT" and "Request export" buttons. ChatGPT loads only after a click. The chat list takes over this page later (T08). |
| D11 | "New window" and "Browser" open **the chat being viewed**. If the current page is not a chat, they open the ChatGPT front page. |
| D12 | Links from ChatGPT to other websites open in the **default system browser**. Sign-in windows (for example Google) stay inside the app. |
| D13 | A picture made by ChatGPT **counts as a message**: its date counts for "last chat" and the transcript shows `[Image]`. Other tool events stay excluded. (User, 2026-12-14.) |
| D14 | An impossible date in the export, such as 1970, is **shown as it is**. Such a chat sorts as the oldest and can be a deletion candidate. Only a missing or unreadable date is unknown. (User, 2026-12-14.) |
| D15 | If the user picks **one numbered part** of a split export, the other numbered parts in the same folder are read too, and the import result says how many files were read. (User, 2026-12-14.) |
| D16 | If one export holds the same chat twice and the copies **differ on project or archived status**, that status becomes **unknown**, so the chat can never be a deletion candidate. The content comes from the most recent copy. (User, 2026-12-14.) |
| D17 | If a numbered part is missing in the middle of an export, the import **goes on with a warning** that the list is incomplete. A missing last part, or a missing part 0, cannot be noticed. (User, 2026-12-14.) |
| D18 | The archived filter has **three choices**: hide archived (default), show all, only archived. Chats with an unknown archived status appear in the first two, not in "only archived". (User, 2026-12-14; the second sentence follows from D3.) |
| D19 | A chat whose ID does not have the usual form (a UUID in small letters) has **no valid link**. It stays in the list, but it cannot be a deletion candidate or be opened from the app. (Answers Q3; user, 2026-12-14.) |
| D20 | The deletion review lists the candidates, and below them **the selected chats that do not qualify, with the reasons**. (User, 2026-12-14.) |
| D21 | The CSV has one row per visible checked chat, **without messages**. Columns: Title, Last message, Created, Updated, Project status (inferred), Project ID, Archived, Messages, Link, Chat ID. Dates are in Windows local time. (Answers Q2; user, 2026-12-14.) |
| D22 | The deletion review opens as **a tab in the main window**. Double-clicking a chat there opens it in another tab. (User, 2026-12-14.) |
| D23 | While the chat list is on screen, "New window" and "Browser" open **the selected chat**, or the ChatGPT front page if none is selected. They are disabled if the selected chat has no valid link. (Extends D11; user, 2026-12-14.) |
| D24 | Check marks **stay after a new import** for chats that are still in it, because the user has not deleted those yet. (User, 2026-12-14.) |
| D25 | "I deleted this" marks **only the one selected chat**, never all checked chats. (User, 2026-12-14.) |
| D26 | The button is in the **chat list and in the deletion review**. A marked chat disappears from the review at once, so that the review shows what is left to delete. (User, 2026-12-14.) |
| D27 | A wrong mark is undone through a **filter choice that shows only the marked chats**, with a button there to undo the mark. There is no separate quick undo. (User, 2026-12-14.) |
| D28 | A marked chat that comes back with a new import (D9) **can still be a deletion candidate**. Its label is also shown in the deletion review. (User, 2026-12-14.) |
| D29 | Undoing a mark **removes it completely**, also the label of a chat that came back and was then marked again. (User, 2026-12-14.) |
| D30 | The README is in the **repository root**, so that GitHub shows it on the front page. (Answers Q4; user, 2026-12-14.) |

## Bulk delete (user, 2026-12-15)
The full design is in [BULK_DELETE_SPEC.md](BULK_DELETE_SPEC.md), which the user approved on 2026-12-15, including the exception to the hard limits.

| ID | Decision |
|---|---|
| D31 | Deleting by hand, one chat at a time, is not acceptable. The app will **delete the chosen candidates automatically, one by one, through the official ChatGPT site**. This lifts the ban on automated deletion and on controlling the site for this feature only. |
| D32 | The app must **notice when the site has changed** and stop. |
| D33 | A chat deleted this way **keeps its data in the app and is visibly marked as deleted, in red**. It stays visible in the review and in the main list. This replaces the hiding in D8 and D26 and extends the filter of D27. (Answers Q6.) |
| D34 | The maximum number of chats per run is **a setting**. (The starting value of 5 is a proposal.) |
| D35 | If a later import still contains a chat that was deleted on the site, for example because the export was made before the deletion, the chat is **shown in red as deleted**. If the app checked the deletion itself, the chat is never a candidate again. A chat marked by hand keeps the label of D9, now in red, and can still be a candidate (D28), because the app did not check that deletion. |
| D36 | The app **keeps its copy of a deleted chat after later imports**, also if they no longer contain the chat. (Answers Q8.) |
| D37 | If the site offers to delete the uploaded files together with a chat, the app **always clears that choice**. Files that were only in the chat may still be lost. (Answers Q7.) |
| D38 | The time between two chats is **a setting**, 30 seconds at first. It replaces the fixed 3 seconds, after ChatGPT temporarily stopped loading chats following several runs. The app still stops when the site reports a limit; it never waits a limit out or gets around it. (The range of 3 to 600 seconds is a proposal.) |
| D39 | A button **removes everything the app has saved about chats** from this computer: the import, the red marks, the copies of deleted chats and the log. The sign-in and the settings stay, and the account does not change. A deleted chat that is in a later import then looks like an ordinary chat. |

## Findings from a real export
The user allowed one run of a tool that prints only field names, kinds of values and counts, on the export of 2026-12-12. This permission does not cover later exports or any other reading.

- `project_id`, `gizmo_id` and `gizmo_type` do not exist. `conversation_template_id` is the only project marker: a `g-p-` ID in project chats, and null in all others.
- `memory_scope` is `global_enabled` in every chat without a project. Other values occur only in project chats, so they count as a hint of a project.
- `is_archived` is always present, and false in every chat.
- In every chat, `conversation_id` and `id` are the same, the link is valid (D19), the active branch is complete and the last message has a date. No top-level field occurs twice in one chat.

## Open questions
Ask before starting the task that each one blocks.

| ID | Blocks | Question |
|---|---|---|
| Q1 | T10 | How does a real export mark a custom GPT chat **inside a project**? If it carries only the custom GPT's ID, D2 would list a project chat as a deletion candidate. The real export of 2026-12-12 marks no chat as a custom GPT chat, although the user thinks they have used custom GPTs, so it cannot answer this. A web search on 2026-12-14 found a copy of OpenAI's help page on projects that says custom GPT chats cannot be moved into a project; this was not checked on the site. The user put this question off on 2026-12-14. Until it is answered, a chat whose only marker is a custom GPT's ID in `conversation_template_id` stays **unknown**, which is stricter than D2. |
