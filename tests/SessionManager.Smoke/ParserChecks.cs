using System.Text;
using SessionManager.Core;

namespace SessionManager.Smoke;

/// <summary>Odd and damaged records. The export format is unofficial, so none of these may crash the import.</summary>
internal static class ParserChecks
{
    private const string Uuid = "00000000-0000-4000-8000-000000000001";

    private const string Branch = """
        "current_node":"2","mapping":{
          "0":{"message":null,"parent":null},
          "1":{"message":{"author":{"role":"user"},"create_time":100,"content":{"parts":["Hi"]}},"parent":"0"},
          "2":{"message":{"author":{"role":"assistant"},"create_time":200,"content":{"parts":["Hello"]}},"parent":"1"}}
        """;

    public static void Run()
    {
        MembershipChecks();
        BranchChecks();
        MessageChecks();
        FieldChecks();
        RepeatedFieldChecks();
        FileChecks();
    }

    private static void MembershipChecks()
    {
        void Is(string name, string fields, Membership expected, string? projectId = null)
        {
            var chat = One(fields);
            Test.Check($"membership: {name}", expected, chat.Membership);
            Test.Check($"membership: {name}, project ID", projectId, chat.ProjectId);
        }

        Is("null association", """ "gizmo_id":null """, Membership.InferredStandalone);
        Is("null project", """ "project_id":null """, Membership.InferredStandalone);
        Is("custom GPT", """ "gizmo_id":"g-abc" """, Membership.InferredStandalone);
        Is("custom GPT whose ID starts with p", """ "gizmo_id":"g-pabc" """, Membership.InferredStandalone);
        Is("project ID", """ "project_id":"p1","gizmo_id":null """, Membership.InferredProject, "p1");
        Is("project gizmo", """ "gizmo_id":"g-p-abc" """, Membership.InferredProject, "g-p-abc");
        Is("custom GPT with project ID", """ "gizmo_id":"g-abc","project_id":"p1" """, Membership.InferredProject, "p1");
        Is("custom GPT with project template", """ "gizmo_id":"g-abc","conversation_template_id":"g-p-x" """,
            Membership.InferredProject, "g-p-x");
        Is("nothing stated", """ "title":"x" """, Membership.Unknown);
        Is("unrecognized ID", """ "gizmo_id":"abc" """, Membership.Unknown);
        Is("empty ID", """ "gizmo_id":"" """, Membership.Unknown);
        Is("wrong type", """ "project_id":{"id":1},"gizmo_id":null """, Membership.Unknown);
        // The two shapes in the real export of 2026-12-12, which has no project_id or gizmo_id.
        Is("real export, no project", """ "conversation_template_id":null,"memory_scope":"global_enabled" """,
            Membership.InferredStandalone);
        Is("real export, project", """ "conversation_template_id":"g-p-abc","memory_scope":"global_enabled" """,
            Membership.InferredProject, "g-p-abc");
        Is("only a null template", """ "conversation_template_id":null """, Membership.InferredStandalone);
        Is("null template with another project field", """ "conversation_template_id":null,"project":"p1" """, Membership.Unknown);
        Is("null template with project memory", """ "conversation_template_id":null,"memory_scope":"project_enabled" """,
            Membership.Unknown);
        Is("null template with unfamiliar memory", """ "conversation_template_id":null,"memory_scope":7 """, Membership.Unknown);
        Is("null template and null memory", """ "conversation_template_id":null,"memory_scope":null """,
            Membership.InferredStandalone);
        Is("only project memory", """ "memory_scope":"project_enabled" """, Membership.Unknown);
        Is("only general memory", """ "memory_scope":"global_enabled" """, Membership.Unknown);
        // It may be in a project (Q1).
        Is("only a custom GPT template", """ "conversation_template_id":"g-abc" """, Membership.Unknown);
        Is("template of wrong type", """ "conversation_template_id":0 """, Membership.Unknown);
        Is("unfamiliar project field", """ "gizmo_id":null,"project":{"id":"p1"} """, Membership.Unknown);
        Is("null project field", """ "gizmo_id":null,"project":null """, Membership.InferredStandalone);
        Is("custom GPT type", """ "gizmo_id":"g-abc","gizmo_type":"gpt" """, Membership.InferredStandalone);
        Is("unfamiliar type", """ "gizmo_id":"g-abc","gizmo_type":"other" """, Membership.Unknown);
        Is("cut-off ID", """ "gizmo_id":"g-" """, Membership.Unknown);
        Is("cut-off project ID", """ "gizmo_id":"g-p" """, Membership.Unknown);
    }

    private static void BranchChecks()
    {
        var good = One(Branch);
        Test.Check("branch: last message", DateTimeOffset.FromUnixTimeSeconds(200), good.LastMessage);
        Test.Check("branch: complete", true, good.BranchComplete);

        void Broken(string name, string oldText, string newText, int messages)
        {
            var chat = One(Changed(oldText, newText));
            Test.Check($"branch: {name}, date", null, chat.LastMessage);
            Test.Check($"branch: {name}, complete", false, chat.BranchComplete);
            Test.Check($"branch: {name}, messages", messages, chat.MessageCount);
        }

        Broken("no mapping", "\"mapping\"", "\"other\"", 0);
        Broken("no current message", "\"current_node\":\"2\"", "\"current_node\":null", 0);
        Broken("current message missing", "\"current_node\":\"2\"", "\"current_node\":\"9\"", 0);
        Broken("parent missing", "\"parent\":\"1\"", "\"parent\":\"9\"", 1);
        Broken("cycle", "\"parent\":\"0\"", "\"parent\":\"2\"", 2);
        Broken("parent of wrong type", "\"parent\":\"1\"", "\"parent\":7", 1);
        Broken("message of wrong type", "\"message\":null", "\"message\":\"x\"", 2);
        Broken("message without a role", "{\"role\":\"user\"}", "null", 1);
        Broken("unfamiliar role", "\"role\":\"user\"", "\"role\":\"other\"", 1);
        Broken("message that does not name its parent", ",\"parent\":\"1\"", "", 1);
        Broken("undecodable parent", "\"parent\":\"1\"", "\"parent\":\"\\ud800\"", 1);

        Test.Check("branch: latest date is not on the last message", DateTimeOffset.FromUnixTimeSeconds(300),
            One(Changed(":100,", ":300,")).LastMessage);
        Test.Check("branch: one undated message", null, One(Changed(":100,", ":null,")).LastMessage);
        Test.Check("branch: undecodable field in a message", DateTimeOffset.FromUnixTimeSeconds(200),
            One(Changed("{\"role\":\"user\"}", "{\"role\":\"user\"},\"\\ud800\":1")).LastMessage);
        Test.Check("branch: undecodable node off the branch", DateTimeOffset.FromUnixTimeSeconds(200),
            One(Changed("\"0\":{", "\"\\ud800\":{},\"0\":{")).LastMessage);

        // A blank reply is not shown, but its date still counts.
        var blank = One(Changed("\"Hello\"", "\"\""));
        Test.Check("branch: blank reply, date", DateTimeOffset.FromUnixTimeSeconds(200), blank.LastMessage);
        Test.Check("branch: blank reply, messages", 1, blank.MessageCount);
        Test.Check("branch: blank reply, transcript", "You:\nHi", blank.Transcript);
        Test.Check("branch: undated blank reply", null,
            One(Changed(":200,\"content\":{\"parts\":[\"Hello\"]}", ":null,\"content\":{\"parts\":[\"\"]}")).LastMessage);
        Test.Check("branch: no messages", null,
            One(""" "current_node":"0","mapping":{"0":{"message":null}} """).LastMessage);
    }

    private static void MessageChecks()
    {
        void Says(string name, string role, string fields, string expected, bool? dated = null)
        {
            var chat = One($$"""
                "current_node":"1",
                "mapping":{"1":{"message":{"create_time":100,"author":{"role":"{{role}}"},{{fields}} },"parent":null } }
                """);
            Test.Check($"message: {name}", expected, chat.Transcript);
            Test.Check($"message: {name}, dated", dated ?? expected.Length > 0, chat.LastMessage is not null);
            Test.Check($"message: {name}, complete", true, chat.BranchComplete);
        }

        const string text = """ "content":{"content_type":"text","parts":["Hi"]} """;

        Says("user", "user", text, "You:\nHi");
        Says("hidden", "user", text + """ ,"metadata":{"is_visually_hidden_from_conversation":true} """, "");
        Says("system", "system", text, "");
        Says("developer", "developer", text, "");
        Says("tool result", "tool", text, "");
        Says("picture made by ChatGPT", "tool",
            """ "content":{"parts":["Internal note",{"content_type":"image_asset_pointer"}]} """, "ChatGPT:\n[Image]");
        Says("hidden picture", "tool",
            """ "content":{"parts":[{"content_type":"image_asset_pointer"}]},"metadata":{"is_visually_hidden_from_conversation":true} """,
            "");
        Says("tool call", "assistant", text + """ ,"recipient":"python" """, "");
        Says("blank", "assistant", """ "content":{"parts":[" "]} """, "", dated: true);
        Says("image and text", "user",
            """ "content":{"parts":[{"content_type":"image_asset_pointer"},"What is this?"]} """,
            "You:\n[Image]\nWhat is this?");
        Says("voice", "user",
            """ "content":{"parts":[{"content_type":"audio_transcription","text":"Hello"}]} """, "You:\nHello");
        Says("code", "assistant", """ "content":{"content_type":"code","text":"1+1"} """, "ChatGPT:\n1+1");
        Says("reasoning", "assistant",
            """ "content":{"content_type":"thoughts","thoughts":[]} """, "ChatGPT:\n[Reasoning]");
        Says("no content", "assistant", """ "content":null """, "ChatGPT:\n[Content that cannot be shown here]");
        Says("cut-off emoji", "user",
            """ "content":{"parts":["a\ud83d b😀 c\\ud83d"]} """, "You:\na� b\U0001F600 c\\ud83d");
    }

    private static void FieldChecks()
    {
        var odd = One("""
            "title":7,"create_time":"yesterday","update_time":1e300,"is_archived":"no","mapping":[],"current_node":{}
            """);
        Test.Check("fields: title", null, odd.Title);
        Test.Check("fields: created", null, odd.Created);
        Test.Check("fields: updated", null, odd.Updated);
        Test.Check("fields: archived", null, odd.Archived);
        Test.Check("fields: archived true", true, One(""" "is_archived":true """).Archived);
        Test.Check("fields: implausible date", DateTimeOffset.UnixEpoch, One(""" "create_time":0 """).Created);
        Test.Check("fields: blank title", null, One(""" "title":"  " """).Title);
        Test.Check("fields: part of a second", DateTimeOffset.FromUnixTimeMilliseconds(1500),
            One(""" "create_time":1.5 """).Created);
    }

    /// <summary>A field that occurs twice is ambiguous, so what it says must become unknown in either order.</summary>
    private static void RepeatedFieldChecks()
    {
        const string safe = """ "conversation_template_id":null,"is_archived":false, """ + Branch;

        void Excluded(string name, ExclusionReason reason, string fields)
        {
            var review = DeletionReview.Of([Parse($"[{{\"id\":\"{Uuid}\",{fields}}}]").Conversations.Single()]);
            Test.Check($"repeated: {name}, not a candidate", 0, review.Candidates.Count);
            Test.Check($"repeated: {name}, reasons", reason.ToString(),
                string.Join(",", review.Excluded.SelectMany(e => e.Reasons)));
        }

        // Without this, the checks below could pass for another reason.
        Test.Check("repeated: nothing repeated is a candidate", 1,
            DeletionReview.Of([Parse($"[{{\"id\":\"{Uuid}\",{safe}}}]").Conversations.Single()]).Candidates.Count);

        Excluded("project, then none", ExclusionReason.UnknownMembership, """ "conversation_template_id":"g-p-1", """ + safe);
        Excluded("none, then project", ExclusionReason.UnknownMembership, safe + """ ,"conversation_template_id":"g-p-1" """);
        Excluded("project ID, then none", ExclusionReason.UnknownMembership,
            """ "project_id":"p1","project_id":null, """ + safe);
        Excluded("memory", ExclusionReason.UnknownMembership,
            safe + """ ,"memory_scope":"project_enabled","memory_scope":"global_enabled" """);
        Excluded("another project field", ExclusionReason.UnknownMembership,
            safe + """ ,"project":"p1","project":null """);
        Excluded("archived, then not", ExclusionReason.UnknownArchived, """ "is_archived":true, """ + safe);
        Excluded("not archived, then archived", ExclusionReason.UnknownArchived, safe + """ ,"is_archived":true """);
        Excluded("current message", ExclusionReason.UnknownDate, """ "current_node":"1", """ + safe);
        Excluded("messages", ExclusionReason.UnknownDate, """ "mapping":{}, """ + safe);

        void Undated(string name, string oldText, string newText) =>
            Excluded(name, ExclusionReason.UnknownDate,
                safe.Replace(Branch, Changed(oldText, newText), StringComparison.Ordinal));

        Undated("date of a message", "\"create_time\":100", "\"create_time\":900,\"create_time\":100");
        Undated("parent", "\"parent\":\"1\"", "\"parent\":\"0\",\"parent\":\"1\"");
        Undated("message in the chat", "\"1\":{", "\"1\":{\"message\":null},\"1\":{");
        Undated("damaged message in the chat", "\"1\":{", "\"1\":7,\"1\":{");

        // Each of these decides whether the message at 900 counts, so neither date may be shown as known.
        void Doubtful(string name, string message) =>
            Excluded(name, ExclusionReason.UnknownDate, $$"""
                "conversation_template_id":null,"is_archived":false,"current_node":"1","mapping":{
                  "0":{"message":{"author":{"role":"user"},"create_time":100,"content":{"parts":["Hi"]} },"parent":null},
                  "1":{"message":{"create_time":900,{{message}} },"parent":"0"} }
                """);

        const string tool = """ "author":{"role":"tool"}, """;
        const string assistant = """ "author":{"role":"assistant"}, """;
        const string picture = """ {"content_type":"image_asset_pointer"} """;
        Doubtful("content of a picture", tool + $$""" "content":{"parts":[{{picture}}]},"content":{"parts":[{{picture}}]} """);
        Doubtful("parts of a picture", tool + $$""" "content":{"parts":[{{picture}}],"parts":[{{picture}}]} """);
        Doubtful("type of a picture",
            tool + """ "content":{"parts":[{"content_type":"text","content_type":"image_asset_pointer"}]} """);
        Doubtful("type of a single picture",
            tool + """ "content":{"content_type":"text","content_type":"image_asset_pointer"} """);
        Doubtful("recipient", assistant + """ "recipient":"python","recipient":"all","content":{"parts":["x"]} """);
        Doubtful("hidden flag", assistant + """
            "content":{"parts":["x"]},"metadata":{"is_visually_hidden_from_conversation":true,
            "is_visually_hidden_from_conversation":false}
            """);
        Doubtful("metadata", assistant + """
            "content":{"parts":["x"]},"metadata":{"is_visually_hidden_from_conversation":true},"metadata":{}
            """);
        Doubtful("role", """ "author":{"role":"tool","role":"assistant"},"content":{"parts":["x"]} """);

        Test.Check("repeated: a project marker elsewhere still counts", Membership.InferredProject,
            One(""" "gizmo_id":null,"gizmo_id":null,"project_id":"p1" """).Membership);
        Test.Check("repeated: chat ID", 1, Parse("""[{"id":"a","id":"b"}]""").Skipped);
        Test.Check("repeated: conversation ID next to another ID", 1,
            Parse("""[{"id":"a","conversation_id":"b","conversation_id":"c"}]""").Skipped);
        Test.Check("repeated: title", null, One(""" "title":"a","title":"b" """).Title);
    }

    private static void FileChecks()
    {
        byte[] damaged = [.. """[{"id":"a","title":"x"""u8, 0xFF, .. "\"}]"u8];
        Test.Check("file: damaged character in a title", "x\uFFFD",
            ExportParser.Parse(new MemoryStream(damaged)).Conversations.Single().Title);

        var mixed = Parse("""
            [null, 3, "x", {}, {"title":"no ID"}, {"id":5}, {"id":" "}, {"id":"bad \ud800"},
             {"id":"a"}, {"conversation_id":"b"}]
            """);
        Test.Check("file: readable records", "a,b", string.Join(",", mixed.Conversations.Select(c => c.Id)));
        Test.Check("file: skipped records", 8, mixed.Skipped);
        Test.Check("file: undecodable field name, which may be about a project", 1,
            Parse("""[{"id":"a","conversation_template_id":null,"\ud800":1}]""").Skipped);
        Test.Check("file: empty list", 0, Parse("[]").Conversations.Count);

        void Refused(string name, string json)
        {
            var refused = false;
            try
            {
                Parse(json);
            }
            catch (InvalidDataException)
            {
                refused = true;
            }

            Test.Check($"file: {name} is refused", true, refused);
        }

        Refused("cut-off JSON", """[{"id":"a"}""");
        Refused("empty file", "");
        Refused("endless nesting", new string('[', 2000) + new string(']', 2000));
        Refused("something other than a list", """{"id":"a"}""");
    }

    private static string Changed(string oldText, string newText)
    {
        // A check that no longer changes anything would pass for the wrong reason.
        Test.Check($"branch: test data contains {oldText}", true, Branch.Contains(oldText, StringComparison.Ordinal));
        return Branch.Replace(oldText, newText, StringComparison.Ordinal);
    }

    private static Conversation One(string fields) => Parse($"[{{\"id\":\"x\",{fields}}}]").Conversations.Single();

    private static ParsedExport Parse(string json) => ExportParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(json)));
}
