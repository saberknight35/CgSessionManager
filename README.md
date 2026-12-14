# ChatGPT Session Manager

A personal Windows desktop app to find old ChatGPT chats and review them for manual cleanup. It reads the official data export that you request from OpenAI, and opens chats on the real ChatGPT site. It never archives or moves anything in your account. Deleting chats for you is being tested, and works only in a test folder for now.

This project is unofficial and not affiliated with OpenAI.

## Run it

You need Windows 10 or 11, the .NET 10 SDK and the Microsoft Edge WebView2 Runtime.

```powershell
dotnet build ChatGPTSessionManager.slnx
dotnet run --project src/SessionManager.Windows
```

In VS Code with the C# extension, you can press F5 instead. There is no installer yet.

To try the app without your own chats, start it with a separate data folder and import `samples/conversations.json`. The chats in that file are made up, so they cannot be opened on the site.

```powershell
dotnet run --project src/SessionManager.Windows -- --data-folder C:\Temp\SessionManagerTest
```

## Use it

1. **Request export** opens the ChatGPT site next to the steps for requesting your data. You do every click on the site yourself. The export can take up to 7 days to arrive.
2. **Import export** reads the ZIP file from OpenAI. Every import replaces the chat list of the last one.
3. Filter the list by title, project status, archived status and the date of the last chat. Click a chat to read it. Double-click it to open it on the site, in a tab.
4. Check the chats that you may want to delete and choose **Review deletion candidates**. The review lists the chats that qualify, and gives the reasons for those that do not.
5. Delete a chat yourself on the official site. Then choose **I deleted this**. The app shows the chat in red as deleted and keeps its copy of it, also after a later import. This mark is only local, and **Undo mark** removes it.

Bulk delete, where the app deletes the chats that you choose one by one on the site, is being tested. It works only if the app was started with `--data-folder`. Deleted chats cannot be restored, so use it only with test chats. It needs ChatGPT in English, and stops if the site does not look as expected. See [its specification](Docs/BULK_DELETE_SPEC.md) and step 10 of the [test plan](Docs/TEST_PLAN.md).

**Save as CSV** saves facts about the checked chats, without their messages. **New window** opens a chat in a separate window, and **Browser** opens it in your default browser.

## Sign in

Sign in on the official site inside the app. The app never asks for your password and does not read cookies or tokens. Tabs and windows share one sign-in, but your default browser has its own. Some sign-in providers refuse to work inside other apps. If that happens, use **Browser**. Closing a tab does not sign you out.

## Known limitations

- The chat list is as old as the export. The app cannot see what changed in the account after that, and shows only how long ago the export was imported.
- "Project" and "No project" are inferred. The export format is unofficial and can change, so check on the site that a chat is outside a project before you delete it.
- The export may not say that a chat used a custom GPT, and it is not known how it marks such a chat inside a project. The app could then show a project chat as "No project", so take extra care with custom GPT chats. If the export does name a custom GPT in `conversation_template_id` and nothing else says where the chat belongs, its status is "Unknown", and it is never a deletion candidate.
- If the same field occurs twice in one chat, what it says counts as unknown, even if both say the same. The chat then shows an unknown project status, archived status or date, or no title. If its ID is in doubt, the chat is skipped and counted as a record that could not be read. The app does not say that this is the reason.
- The app warns about a missing numbered file in the middle of an export, but cannot notice that the last one, or one with number 0, is missing.
- The title search needs the accents: "cafe" does not find "café".
- The preview is plain text and shows only the start of a very long chat. Pictures and files are not shown.
- Importing needs several times the size of the unzipped conversations files in memory, and refuses a single file of more than 1 GB. An import cannot be canceled.
- Closing the app during an import stops the import without a question. The old list stays. An unfinished copy of the new list can stay next to the database, as plain text, until the next import.

## Privacy

The app sends no usage data. It keeps these files in `%LOCALAPPDATA%\ChatGPTSessionManager`:

- `Database\sessions.db`: the imported chats, including all messages, **without encryption**.
- `Database\deleted-marks.json`: the marks of deleted chats.
- `Database\deleted-chats.db`: copies of chats that are marked as deleted, including all messages, **without encryption**. Later imports do not remove them.
- `Database\deletion-log.jsonl`: what bulk delete did, with the titles of the chats.
- `bulk-delete-settings.json`: the maximum number of chats per run and the seconds between chats.
- `WebView2Profile\`: the browser profile with your sign-in.

Keep this folder and your export private. **Clear saved data** removes the four files in `Database`, with any damaged copies of them, and keeps your sign-in and settings. To remove everything, close the app and delete the folder.

## Development

Run the smoke test after every change. It uses only synthetic data. GitHub Actions runs the same build and test on Windows for every push to `main` and every pull request. It does not test the windows of the app.

```powershell
dotnet run --project tests/SessionManager.Smoke -- samples/conversations.json
```

After cloning, run `git config core.hooksPath .githooks` once. This turns on a check that blocks commits with exports, databases or other private files. It is a guard, not a guarantee, so look at what you commit.

- [Backlog](Docs/BACKLOG.md): what is built, and what still needs testing by hand
- [Decisions](Docs/DECISIONS.md): these override the specification
- [Specification](Docs/SPECIFICATION.md)
- [Test plan](Docs/TEST_PLAN.md)

No license has been chosen yet.
