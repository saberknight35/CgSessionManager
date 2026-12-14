using System.Globalization;

namespace SessionManager.Core;

/// <summary>The words for what an export says about a chat. Headings must add that the project status is inferred.</summary>
public static class Labels
{
    public const string Unknown = "Unknown";

    /// <summary>The title on one line, so that a row in a list keeps its height.</summary>
    public static string Title(Conversation chat) => chat.Title is { } title
        ? string.Concat(title.Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c))
        : "(untitled)";

    public static string Project(Membership membership) => membership switch
    {
        Membership.InferredProject => "Project",
        Membership.InferredStandalone => "No project",
        _ => Unknown
    };

    public static string Archived(bool? archived) => archived switch { true => "Yes", false => "No", null => Unknown };

    /// <summary>The count is unknown if part of the chat is missing or damaged.</summary>
    public static string Messages(Conversation chat) =>
        chat.BranchComplete ? chat.MessageCount.ToString(CultureInfo.InvariantCulture) : Unknown;

    public static string Time(DateTimeOffset? time, TimeZoneInfo zone) =>
        time is { } known
            ? TimeZoneInfo.ConvertTime(known, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : Unknown;

    public static string Reason(ExclusionReason reason) => reason switch
    {
        ExclusionReason.InProject => "It seems to be in a project",
        ExclusionReason.UnknownMembership => "Project status is unknown",
        ExclusionReason.Archived => "It is archived",
        ExclusionReason.UnknownArchived => "Archived status is unknown",
        ExclusionReason.UnknownDate => "Last message date is unknown",
        ExclusionReason.NoValidLink => "It has no valid link",
        _ => Unknown
    };

    /// <summary>A short label for a marked chat (D9, D33), or null for any other chat.</summary>
    public static string? Mark(MarkState state) => state switch
    {
        MarkState.Deleted => "Deleted",
        MarkState.StillInExport => "Marked as deleted, still in this export",
        _ => null
    };

    public static string Outcome(DeletionOutcome outcome) => outcome switch
    {
        DeletionOutcome.Deleted => "Deleted",
        DeletionOutcome.Skipped => "Skipped",
        DeletionOutcome.Unclear => "Unclear",
        DeletionOutcome.Failed => "Failed",
        DeletionOutcome.NotStarted => "Not started",
        _ => Unknown
    };

    /// <summary>The number of chats for every result of a run that occurs.</summary>
    public static string Results(IReadOnlyList<DeletionResult> results) =>
        string.Join("   ", Enum.GetValues<DeletionOutcome>()
            .Select(o => (Outcome: o, Count: results.Count(r => r.Outcome == o)))
            .Where(p => p.Count > 0)
            .Select(p => $"{Outcome(p.Outcome)}: {p.Count}"));

    /// <summary>How long ago the export was imported, in calendar days (D8).</summary>
    public static string ImportAge(DateTimeOffset importedAt, DateTimeOffset now, TimeZoneInfo zone)
    {
        var days = (TimeZoneInfo.ConvertTime(now, zone).Date - TimeZoneInfo.ConvertTime(importedAt, zone).Date).Days;
        return days switch
        {
            // The clock of the computer was changed, so there is no age to show.
            < 0 => $"Last import: {Time(importedAt, zone)}",
            0 => "Last import: today",
            1 => "Last import: yesterday",
            _ => $"Last import: {days} days ago"
        };
    }

    /// <summary>What was imported, and how much of it was read (D5, D15).</summary>
    public static string ImportResult(Snapshot snapshot, TimeZoneInfo zone)
    {
        var export = snapshot.Export;
        var text = $"Imported on {Time(snapshot.ImportedAt, zone)}: {Count(export.Conversations.Count, "chat")} "
            + $"from {Count(export.Files.Count, "file")}.";
        return export.Skipped == 0 ? text
            : $"{text} {Count(export.Skipped, "record")} could not be read and {(export.Skipped == 1 ? "was" : "were")} skipped.";
    }

    /// <summary>A warning if the numbering of the files has gaps, or null (D17).</summary>
    public static string? MissingParts(ImportedExport export) => export.MissingParts switch
    {
        [] => null,
        [var part] when !part.Contains('-') => $"This list is incomplete: part {part} of the export is missing.",
        var parts => $"This list is incomplete: parts {string.Join(", ", parts)} of the export are missing."
    };

    /// <summary>How many chats are checked, and how many of those the filters hide.</summary>
    public static string Checked(ChatList list)
    {
        var shown = list.CheckedShown.Count;
        var hidden = list.HiddenChecked;
        return hidden == 0
            ? $"{shown} checked"
            : $"{shown} checked, and {hidden} more hidden by the filters. Hidden chats are left out of the actions.";
    }

    private static string Count(int number, string noun) => $"{number} {noun}{(number == 1 ? "" : "s")}";
}
