using SessionManager.Core;

namespace SessionManager.Smoke;

/// <summary>The CSV file with facts about the selected chats.</summary>
internal static class CsvChecks
{
    private const string Header =
        "\"Title\",\"Last message\",\"Created\",\"Updated\",\"Project status (inferred)\",\"Project ID\",\"Archived\","
        + "\"Messages\",\"Link\",\"Chat ID\"\r\n";

    private const string Id = "11111111-2222-3333-4444-555555555555";

    public static void Run()
    {
        var jakarta = TimeZoneInfo.CreateCustomTimeZone("UTC7", TimeSpan.FromHours(7), null, null);
        Test.Check("csv: no chats", Header, CsvExport.Text([], jakarta));

        Conversation[] chats =
        [
            new()
            {
                Id = Id, Title = "Old chat", Membership = Membership.InferredStandalone, Archived = false,
                Created = new(2023, 1, 1, 10, 0, 0, TimeSpan.Zero), Updated = new(2025, 1, 1, 10, 0, 59, TimeSpan.Zero),
                LastMessage = new(2023, 12, 31, 17, 5, 0, TimeSpan.Zero), MessageCount = 1234, BranchComplete = true,
                Transcript = "SECRET"
            },
            new() { Id = "odd", Membership = Membership.InferredProject, ProjectId = "g-p-1", Archived = true, MessageCount = 1 },
            new() { Id = "unknown" }
        ];
        var text = CsvExport.Text(chats, jakarta);
        Test.Check("csv: rows",
            Header
            + "\"Old chat\",\"2024-01-01 00:05\",\"2023-01-01 17:00\",\"2025-01-01 17:00\",\"No project\",\"\",\"No\","
            + $"\"1234\",\"https://chatgpt.com/c/{Id}\",\"{Id}\"\r\n"
            + "\"\",\"Unknown\",\"Unknown\",\"Unknown\",\"Project\",\"g-p-1\",\"Yes\",\"Unknown\",\"\",\"odd\"\r\n"
            + "\"\",\"Unknown\",\"Unknown\",\"Unknown\",\"Unknown\",\"\",\"Unknown\",\"Unknown\",\"\",\"unknown\"\r\n",
            text);

        void Title(string name, string title, string cell)
        {
            var row = CsvExport.Text([new Conversation { Id = "x", Title = title }], jakarta)[Header.Length..];
            Test.Check($"csv: {name}", $"{cell},\"Unknown\"", row[..Math.Min(row.Length, cell.Length + 10)]);
        }

        Title("comma", "a, b", "\"a, b\"");
        Title("quotes", "say \"hi\"", "\"say \"\"hi\"\"\"");
        Title("line breaks", "a\r\nb\nc", "\"a\r\nb\nc\"");
        Title("semicolon and tab", "a;=1\t=2", "\"a;=1\t=2\"");
        Title("equals sign", "=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"");
        Title("plus", "+1", "\"'+1\"");
        Title("minus", "-1", "\"'-1\"");
        Title("at sign", "@SUM(1)", "\"'@SUM(1)\"");
        Title("wide equals sign", "＝1", "\"'＝1\"");
        Title("formula after spaces", "\t =1", "\"'\t =1\"");
        Title("equals sign later on", "1=1", "\"1=1\"");

        var formulaId = CsvExport.Text([new Conversation { Id = "=1", ProjectId = "=2" }], jakarta);
        Test.Check("csv: formula in the IDs", true, formulaId.Contains("\"'=2\"") && formulaId.EndsWith("\"'=1\"\r\n"));

        var folder = Directory.CreateTempSubdirectory("SessionManager.Smoke-");
        try
        {
            var path = Path.Combine(folder.FullName, "chats.csv");
            File.WriteAllText(path, new string('x', 5000));
            CsvExport.Save(path, [new Conversation { Id = "x", Title = "é\U0001F600" }], jakarta);
            var bytes = File.ReadAllBytes(path);
            Test.Check("csv: byte order mark", true, bytes.AsSpan().StartsWith((byte[])[0xEF, 0xBB, 0xBF]));
            Test.Check("csv: accents and emoji", true, bytes.AsSpan().IndexOf("é\U0001F600"u8) > 0);
            Test.Check("csv: an old file is replaced", false, bytes.AsSpan().IndexOf("xxx"u8) >= 0);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
