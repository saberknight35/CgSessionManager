namespace SessionManager.Core;

/// <summary>The files in which the app keeps chats and what happened to them.</summary>
public static class LocalData
{
    public const string Chats = "sessions.db";
    public const string Marks = "deleted-marks.json";
    public const string Copies = "deleted-chats.db";
    public const string Log = "deletion-log.jsonl";

    /// <summary>
    /// Deletes all of these files, with the damaged and unfinished ones next to them (D39). Nothing else in the folder is
    /// touched. The log goes first, because it cannot be deleted while a window of the app is deleting chats. The marks go
    /// last, so that no deleted chat looks like an ordinary one if this fails halfway.
    /// </summary>
    /// <exception cref="IOException">A file is in use. The files before it are already gone.</exception>
    /// <exception cref="UnauthorizedAccessException">Windows does not allow deleting a file.</exception>
    public static void Clear(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var name in new[] { Log, Chats, Copies, Marks })
        {
            // Next to "sessions.db" there can be "sessions.db.new", "sessions.db-journal" and "sessions.db.damaged2".
            foreach (var file in Directory.GetFiles(folder)
                .Where(f => Path.GetFileName(f) is var found && (found == name || found.StartsWith(name + ".", StringComparison.Ordinal)
                    || found.StartsWith(name + "-", StringComparison.Ordinal))))
            {
                File.Delete(file);
            }
        }
    }
}
