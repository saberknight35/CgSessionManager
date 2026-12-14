using System.Text;

namespace SessionManager.Core;

/// <summary>Writes facts about chats, without their messages, to a CSV file that Excel can open (D21).</summary>
public static class CsvExport
{
    private static readonly string[] Header =
    [
        "Title", "Last message", "Created", "Updated", "Project status (inferred)", "Project ID", "Archived", "Messages",
        "Link", "Chat ID"
    ];

    /// <param name="selected">The chats that are both checked and visible, in the order of the list.</param>
    /// <param name="zone">The time zone for the dates. The app uses the one of Windows.</param>
    /// <exception cref="IOException">The file cannot be written, for example because it is open in Excel.</exception>
    /// <exception cref="UnauthorizedAccessException">Windows does not allow writing here.</exception>
    public static void Save(string path, IEnumerable<Conversation> selected, TimeZoneInfo zone) =>
        // Without the byte order mark, Excel would garble accents and emoji.
        File.WriteAllText(path, Text(selected, zone), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

    public static string Text(IEnumerable<Conversation> selected, TimeZoneInfo zone)
    {
        var text = new StringBuilder();
        foreach (var row in selected.Select(c => Row(c, zone)).Prepend(Header))
        {
            text.AppendJoin(',', row.Select(Cell)).Append("\r\n");
        }

        return text.ToString();
    }

    private static string[] Row(Conversation chat, TimeZoneInfo zone) =>
    [
        chat.Title ?? "",
        Labels.Time(chat.LastMessage, zone),
        Labels.Time(chat.Created, zone),
        Labels.Time(chat.Updated, zone),
        Labels.Project(chat.Membership),
        chat.ProjectId ?? "",
        Labels.Archived(chat.Archived),
        Labels.Messages(chat),
        SiteUrls.ForChat(chat.Id)?.AbsoluteUri ?? "",
        chat.Id
    ];

    /// <summary>
    /// Every cell is quoted. The title comes first, so a semicolon or tab in it cannot start a new cell even where Excel
    /// expects another separator than the comma. Text that Excel could run as a formula gets an apostrophe in front.
    /// </summary>
    private static string Cell(string value)
    {
        var start = value.AsSpan().TrimStart();
        var isFormula = !start.IsEmpty && "=+-@＝＋－＠".Contains(start[0]);
        return $"\"{(isFormula ? "'" : "")}{value.Replace("\"", "\"\"")}\"";
    }
}
