namespace SessionManager.Core;

/// <summary>Keeps the records of a run in the files of the app.</summary>
/// <param name="importedAt">The time of the import that the chats are from.</param>
public sealed class DeletionRecords(
    DeletionLog log, DeletedCopyStore copies, MarkStore marks, DateTimeOffset importedAt) : IDeletionRecords
{
    // The marks are read again for every chat, because another window of the app can change them.
    public bool IsCandidate(Conversation chat) =>
        DeletionReview.Of([chat]).Candidates.Count == 1
        && marks.Load().StateOf(chat.Id, importedAt) != MarkState.Deleted;

    public void KeepCopy(Conversation chat) => copies.Save([chat]);

    public void LogAboutToDelete(Conversation chat) => Log(chat, null, "");

    public void LogResult(DeletionResult result) => Log(result.Chat, result.Outcome, result.Reason);

    public void MarkDeleted(Conversation chat) => marks.Update(m => m.WithVerified(chat.Id, importedAt));

    private void Log(Conversation chat, DeletionOutcome? outcome, string reason) =>
        log.Write(new DeletionLogEntry(DateTimeOffset.Now, chat.Id, Labels.Title(chat), outcome, reason));
}
