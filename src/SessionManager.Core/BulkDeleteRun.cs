namespace SessionManager.Core;

/// <summary>What the site did when it was asked for one step. Anything but the expected answer stops the run (D32).</summary>
public enum SiteAnswer
{
    Ok,

    /// <summary>Somebody is signed in, and the site says that this chat does not exist or cannot be opened.</summary>
    ChatUnavailable,

    ControlMissing,

    /// <summary>More than one control matches. The app never picks one.</summary>
    ControlAmbiguous,

    SignedOut,

    /// <summary>The site asks whether the visitor is a person. The app never answers that.</summary>
    HumanCheck,

    TooManyRequests,
    UnfamiliarPage,
    UnfamiliarLanguage,
    Offline,
    ViewerStopped
}

/// <summary>What the page of a chat says about a project.</summary>
public enum ProjectSign
{
    Unclear,
    InProject,
    NotInProject
}

/// <summary>
/// The official site, one step at a time. Every step checks the page before and after it, and does nothing if a control does
/// not match exactly once. It decides nothing: <see cref="BulkDeleteRun"/> does.
/// </summary>
public interface IDeletionSite
{
    /// <summary>The address that the site shows now.</summary>
    string? Address { get; }

    /// <summary>Loads the address again, even if it is already on screen, and waits until the page is ready.</summary>
    Task<SiteAnswer> OpenChatAsync(Uri address, CancellationToken cancel);

    Task<ProjectSign> FindProjectAsync(CancellationToken cancel);

    /// <summary>Opens the menu of the chat on screen and chooses Delete. This does not delete yet.</summary>
    Task<SiteAnswer> OpenDeleteWindowAsync(CancellationToken cancel);

    /// <summary>
    /// Clears the choice to delete uploaded files too, if the site offers it (D37), and checks that there is exactly one
    /// button to confirm.
    /// </summary>
    Task<SiteAnswer> PrepareConfirmationAsync(CancellationToken cancel);

    /// <summary>Deletes the chat, and waits until the site has finished.</summary>
    Task<SiteAnswer> ConfirmAsync(CancellationToken cancel);

    /// <summary>
    /// Loads the address of a chat that was just deleted, and clicks nothing. <see cref="SiteAnswer.Ok"/> means that the site
    /// still opens the chat, also after some seconds: it can show the title of a deleted chat for a while.
    /// </summary>
    Task<SiteAnswer> CheckDeletedAsync(Uri address, CancellationToken cancel);
}

/// <summary>What the app writes down on this computer during a run. Every method may throw if it cannot.</summary>
public interface IDeletionRecords
{
    /// <summary>Whether the chat may be deleted, judged again with the newest marks.</summary>
    bool IsCandidate(Conversation chat);

    /// <summary>Keeps the imported chat after later imports (D36).</summary>
    void KeepCopy(Conversation chat);

    /// <summary>Must be on disk when this returns, so that a crash after it is noticed.</summary>
    void LogAboutToDelete(Conversation chat);

    void LogResult(DeletionResult result);

    void MarkDeleted(Conversation chat);
}

public enum DeletionOutcome
{
    /// <summary>The app checked that the site no longer opens the chat.</summary>
    Deleted,

    Skipped,

    /// <summary>The deletion was confirmed on the site, but the app could not check the result.</summary>
    Unclear,

    /// <summary>Something was not as expected before the deletion was confirmed, so the chat was not deleted.</summary>
    Failed,

    NotStarted
}

/// <param name="Reason">Can be shown. Empty if there is nothing to add.</param>
/// <param name="StopsRun">No other chat may be deleted after this one.</param>
public sealed record DeletionResult(Conversation Chat, DeletionOutcome Outcome, string Reason, bool StopsRun);

/// <param name="Number">1 for the first chat.</param>
/// <param name="IsPause">The app waits before it starts with this chat.</param>
public sealed record DeletionProgress(int Number, int Total, Conversation Chat, bool IsPause = false);

/// <param name="StepLimit">How long one step on the site may take.</param>
/// <param name="Pause">The time between two chats (D38).</param>
/// <param name="CheckPause">The time before the app looks again whether a chat is gone.</param>
public sealed record BulkDeleteTiming(TimeSpan StepLimit, TimeSpan Pause, TimeSpan CheckPause)
{
    /// <summary>How often the app looks whether a chat is gone before the result is unclear.</summary>
    public const int Checks = 4;

    public static BulkDeleteTiming For(BulkDeleteSettings settings) =>
        new(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(settings.PauseSeconds), TimeSpan.FromSeconds(5));
}

/// <summary>
/// Deletes chats one by one through the official site (Docs/BULK_DELETE_SPEC.md). Nothing is clicked twice, and the first
/// thing that is not as expected stops the run. Only looking whether a deleted chat is gone is repeated.
/// </summary>
public sealed class BulkDeleteRun(IDeletionSite site, IDeletionRecords records, BulkDeleteTiming timing)
{
    private const string StoppedByUser = "You stopped the run.";

    /// <param name="chats">The chats that the user confirmed, in the order in which they are deleted.</param>
    /// <param name="maximum">The user's setting (D34). More chats than this are refused before anything happens.</param>
    /// <param name="stop">Stops at once, unless a deletion was already confirmed. Its result is checked first.</param>
    /// <returns>One result for every chat, in the same order.</returns>
    public async Task<IReadOnlyList<DeletionResult>> RunAsync(
        IReadOnlyList<Conversation> chats, int maximum, IProgress<DeletionProgress>? progress, CancellationToken stop)
    {
        if (chats.Count > maximum)
        {
            throw new ArgumentException($"At most {maximum} chats can be deleted in one run.", nameof(chats));
        }

        if (chats.DistinctBy(c => c.Id).Count() != chats.Count)
        {
            throw new ArgumentException("A chat is in the list twice.", nameof(chats));
        }

        var results = new List<DeletionResult>();
        string? ended = null;
        foreach (var chat in chats)
        {
            if (ended is null && results.Count > 0)
            {
                progress?.Report(new DeletionProgress(results.Count + 1, chats.Count, chat, IsPause: true));
                await PauseAsync(stop);
            }

            if (ended is null && stop.IsCancellationRequested)
            {
                ended = StoppedByUser;
            }

            if (ended is not null)
            {
                results.Add(new DeletionResult(chat, DeletionOutcome.NotStarted, ended, StopsRun: true));
                continue;
            }

            progress?.Report(new DeletionProgress(results.Count + 1, chats.Count, chat));
            var result = await RecordAsync(await DeleteAsync(chat, stop));
            results.Add(result);
            if (result.StopsRun)
            {
                ended = result.Outcome == DeletionOutcome.NotStarted ? result.Reason : "The run stopped at an earlier chat.";
            }
        }

        return results;
    }

    private async Task<DeletionResult> DeleteAsync(Conversation chat, CancellationToken stop)
    {
        var confirmed = false;
        try
        {
            return await BeforeConfirmationAsync(chat, stop) ?? await ConfirmAsync();
        }
        catch (OperationCanceledException) when (!confirmed && stop.IsCancellationRequested)
        {
            return Result(DeletionOutcome.NotStarted, StoppedByUser);
        }
        catch (Exception ex)
        {
            var problem = ex is TimeoutException ? "The site took too long." : ex.Message;
            return confirmed ? Unclear(problem) : Result(DeletionOutcome.Failed, $"{problem} This chat was not deleted.");
        }

        async Task<DeletionResult> ConfirmAsync()
        {
            // From here on, the chat may be deleted whatever happens, so Stop waits for the result.
            confirmed = true;
            var answer = await StepAsync(site.ConfirmAsync, CancellationToken.None);
            if (answer != SiteAnswer.Ok)
            {
                return Unclear(Problem(answer, "confirming the deletion"));
            }

            answer = await StepAsync(CheckAsync, CancellationToken.None);
            for (var check = 2; answer == SiteAnswer.Ok && check <= BulkDeleteTiming.Checks; check++)
            {
                // The site can need a while before a deleted chat is gone everywhere.
                await Task.Delay(timing.CheckPause);
                answer = await StepAsync(CheckAsync, CancellationToken.None);
            }

            return answer switch
            {
                SiteAnswer.ChatUnavailable => Result(DeletionOutcome.Deleted, ""),
                SiteAnswer.Ok => Unclear("The site still opens this chat."),
                _ => Unclear(Problem(answer, "checking the deletion"))
            };

            Task<SiteAnswer> CheckAsync(CancellationToken cancel) => site.CheckDeletedAsync(SiteUrls.ForChat(chat.Id)!, cancel);
        }

        DeletionResult Unclear(string problem) =>
            Result(DeletionOutcome.Unclear, $"{problem} Check on the site whether this chat is deleted.");

        DeletionResult Result(DeletionOutcome outcome, string reason) =>
            new(chat, outcome, reason, StopsRun: outcome != DeletionOutcome.Deleted);
    }

    /// <summary>Returns null if only the confirmation is left, or else why the chat is not deleted.</summary>
    private async Task<DeletionResult?> BeforeConfirmationAsync(Conversation chat, CancellationToken stop)
    {
        if (!await Task.Run(() => records.IsCandidate(chat), stop) || SiteUrls.ForChat(chat.Id) is not { } address)
        {
            return Skipped("It is no longer a deletion candidate.");
        }

        var answer = await StepAsync(c => site.OpenChatAsync(address, c), stop);
        if (answer == SiteAnswer.ChatUnavailable)
        {
            return Skipped("The site cannot open this chat. It may already be deleted, or be in another account.");
        }

        if (answer != SiteAnswer.Ok)
        {
            return Failed(Problem(answer, "opening the chat"));
        }

        if (!ShowsChat())
        {
            return Failed("The site opened another page than this chat.");
        }

        var project = SiteUrls.IsInProject(site.Address)
            ? ProjectSign.InProject
            : await StepAsync(site.FindProjectAsync, stop);
        if (project == ProjectSign.InProject)
        {
            return Skipped("On the site, this chat is in a project.");
        }

        if (project != ProjectSign.NotInProject)
        {
            return Failed("The site does not show clearly whether this chat is in a project.");
        }

        answer = await StepAsync(site.OpenDeleteWindowAsync, stop);
        if (answer != SiteAnswer.Ok)
        {
            return Failed(Problem(answer, "choosing Delete in the menu of the chat"));
        }

        answer = await StepAsync(site.PrepareConfirmationAsync, stop);
        if (answer != SiteAnswer.Ok)
        {
            return Failed(Problem(answer, "checking the confirmation window"));
        }

        await Task.Run(() => records.KeepCopy(chat), stop);
        await Task.Run(() => records.LogAboutToDelete(chat), stop);

        // Last of all, because the user or the page could have changed something while the files were written.
        stop.ThrowIfCancellationRequested();
        return ShowsChat() ? null : Failed("The site changed to another page than this chat.");

        bool ShowsChat() => SiteUrls.ChatOrHome(site.Address) == address;

        DeletionResult Skipped(string reason) => new(chat, DeletionOutcome.Skipped, reason, StopsRun: false);

        DeletionResult Failed(string reason) =>
            new(chat, DeletionOutcome.Failed, $"{reason} This chat was not deleted.", StopsRun: true);
    }

    /// <summary>Writes the result down. If that fails, the run stops, but what happened on the site stays the result.</summary>
    private async Task<DeletionResult> RecordAsync(DeletionResult result)
    {
        // A stopped chat is logged too, because the log may already say that it was about to be deleted.
        if (result.Outcome == DeletionOutcome.Deleted)
        {
            // The mark comes first. After a crash between the two, it tells that the deletion was checked.
            await TryAsync(() => records.MarkDeleted(result.Chat), "The chat is deleted, but could not be marked in this app.");
        }

        await TryAsync(() => records.LogResult(result), "The result could not be saved.");
        return result;

        async Task TryAsync(Action write, string failure)
        {
            try
            {
                await Task.Run(write);
            }
            catch (Exception ex)
            {
                result = result with { Reason = $"{result.Reason} {failure} {ex.Message}".Trim(), StopsRun = true };
            }
        }
    }

    private async Task<T> StepAsync<T>(Func<CancellationToken, Task<T>> step, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(stop);
        try
        {
            return await step(cancel.Token).WaitAsync(timing.StepLimit, stop);
        }
        finally
        {
            // A step that took too long must not go on in the background.
            cancel.Cancel();
        }
    }

    private async Task PauseAsync(CancellationToken stop)
    {
        try
        {
            await Task.Delay(timing.Pause, stop);
        }
        catch (OperationCanceledException)
        {
            // The caller checks for this.
        }
    }

    private static string Problem(SiteAnswer answer, string step) => answer switch
    {
        SiteAnswer.ChatUnavailable => "The site can no longer open this chat.",
        SiteAnswer.ControlMissing => $"The site may have changed: a button was not found while {step}.",
        SiteAnswer.ControlAmbiguous => $"The site may have changed: more than one button matched while {step}.",
        SiteAnswer.SignedOut => "Nobody is signed in on the site.",
        SiteAnswer.HumanCheck => "The site asks to check that you are a person.",
        SiteAnswer.TooManyRequests => "ChatGPT has temporarily limited how many chats can be opened. Wait before you try again.",
        SiteAnswer.UnfamiliarLanguage => "The site is in a language that this app does not know.",
        SiteAnswer.Offline => "The site could not be reached.",
        SiteAnswer.ViewerStopped => "The viewer stopped.",
        _ => $"The site may have changed: the page was not as expected while {step}."
    };
}
