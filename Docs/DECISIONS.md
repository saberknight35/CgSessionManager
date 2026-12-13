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

## Open questions
Ask before starting the task that each one blocks.

| ID | Blocks | Question |
|---|---|---|
| Q1 | T10 | How does a real export mark a custom GPT chat **inside a project**? If it carries only the custom GPT's ID, D2 would list a project chat as a deletion candidate. Check on a real export before trusting the review list. |
| Q2 | T07 | Which columns should the CSV contain? The spec only says "metadata". |
| Q3 | T06 | What makes a chat URL "valid" for deletion review? Spec section 4 requires it but gives no rule for IDs. |
| Q4 | T11 | Should `Docs/README.md` move to the repository root? Its links (`docs/...`) assume it is there and are broken now. |
