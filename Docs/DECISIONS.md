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

## Open questions
Ask before starting the task that each one blocks.

| ID | Blocks | Question |
|---|---|---|
| Q1 | T10 | How does a real export mark a custom GPT chat **inside a project**? If it carries only the custom GPT's ID, D2 would list a project chat as a deletion candidate. Check on a real export before trusting the review list. |
| Q2 | T07 | Which columns should the CSV contain? The spec only says "metadata". |
| Q3 | T06 | What makes a chat URL "valid" for deletion review? Spec section 4 requires it but gives no rule for IDs. |
| Q4 | T11 | Should `Docs/README.md` move to the repository root? Its links (`docs/...`) assume it is there and are broken now. |
