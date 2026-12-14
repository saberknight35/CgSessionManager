using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SessionManager.Core;

/// <param name="Skipped">Records that could not be read, for example because they have no ID (D5).</param>
public sealed record ParsedExport(IReadOnlyList<Conversation> Conversations, int Skipped);

/// <summary>
/// Reads one conversations JSON file. The format is unofficial, so any field may be missing, null or the wrong type.
/// </summary>
public static partial class ExportParser
{
    private const double EarliestUnixSecond = -62135596800; // 0001-01-01T00:00:00Z
    private const double LatestUnixSecond = 253402300799; // 9999-12-31T23:59:59Z

    private static readonly JsonElement Ambiguous = JsonElement.Parse("[]");

    /// <exception cref="InvalidDataException">The file is not valid JSON, or is not a list of conversations.</exception>
    public static ParsedExport Parse(Stream json)
    {
        using var document = ParseJson(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("The file is not a list of conversations.");
        }

        var conversations = new List<Conversation>();
        var skipped = 0;
        foreach (var record in document.RootElement.EnumerateArray())
        {
            if (ReadConversation(record) is { } conversation)
            {
                conversations.Add(conversation);
            }
            else
            {
                skipped++;
            }
        }

        return new ParsedExport(conversations, skipped);
    }

    private static JsonDocument ParseJson(Stream json)
    {
        try
        {
            return JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 1000 });
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The file is not valid JSON, or is nested too deeply.", ex);
        }
    }

    private static Conversation? ReadConversation(JsonElement record)
    {
        try
        {
            // With two different IDs, the link could open another chat.
            var id = Id(Get(record, "conversation_id")) ?? Id(Get(record, "id"));
            if (id is null || Repeats(record, "conversation_id"))
            {
                return null;
            }

            var title = Text(Get(record, "title"));
            var (membership, projectId) = InferMembership(record);
            var (messages, complete) = ReadActiveBranch(record);
            var shown = messages.FindAll(m => m.Text.Length > 0);
            return new Conversation
            {
                Id = id,
                Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim(),
                Membership = membership,
                ProjectId = projectId,
                Created = Time(Get(record, "create_time")),
                Updated = Time(Get(record, "update_time")),
                // An undated message could be the latest one, so the answer is then unknown.
                LastMessage = complete && messages.TrueForAll(m => m.Sent is not null) ? messages.Max(m => m.Sent) : null,
                Archived = Get(record, "is_archived").ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    _ => null
                },
                MessageCount = shown.Count,
                Transcript = string.Join("\n\n", shown.Select(m => $"{m.Speaker}:\n{m.Text}")),
                BranchComplete = complete
            };
        }
        catch (InvalidOperationException)
        {
            // A field name cannot be decoded, so it may say something about a project.
            return null;
        }
    }

    /// <summary>
    /// Any project marker means project. Standalone needs a field to say so: project_id or gizmo_id that is null or the ID of
    /// a custom GPT (D2), or conversation_template_id that is null. The last one is the only such field in the real export of
    /// 2026-12-12. If only that field names a custom GPT, the chat stays unknown, because it may still be in a project (Q1).
    /// Everything else, including an unfamiliar hint of a project, also stays unknown.
    /// </summary>
    private static (Membership Membership, string? ProjectId) InferMembership(JsonElement record)
    {
        var project = Get(record, "project_id");
        JsonElement[] gizmos = [Get(record, "gizmo_id"), Get(record, "conversation_template_id")];

        var projectId = Id(project)
            ?? gizmos.Select(Id).FirstOrDefault(id => id?.StartsWith("g-p-", StringComparison.OrdinalIgnoreCase) == true);
        if (projectId is not null)
        {
            return (Membership.InferredProject, projectId);
        }

        var stated = project.ValueKind != JsonValueKind.Undefined
            || gizmos[0].ValueKind != JsonValueKind.Undefined
            || gizmos[1].ValueKind == JsonValueKind.Null;
        var clear = IsEmpty(project) && gizmos.All(g => IsEmpty(g) || IsCustomGpt(Id(g))) && !HasOtherProjectHint(record);
        return (clear && stated ? Membership.InferredStandalone : Membership.Unknown, null);
    }

    // "g-" and "g-p" may be cut-off project IDs.
    private static bool IsCustomGpt(string? id) =>
        id?.Length > 2
        && id.StartsWith("g-", StringComparison.OrdinalIgnoreCase)
        && !id.Equals("g-p", StringComparison.OrdinalIgnoreCase);

    private static bool HasOtherProjectHint(JsonElement record)
    {
        var type = Get(record, "gizmo_type");

        // In the real export of 2026-12-12, only project chats had another memory scope than this one.
        var memory = Get(record, "memory_scope");
        return (!IsEmpty(type) && Id(type) != "gpt")
            || (!IsEmpty(memory) && Id(memory) != "global_enabled")
            || record.EnumerateObject().Any(p =>
                !IsEmpty(p.Value) && p.Name.Contains("project", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Follows the parents of the current message to the start, so edited and regenerated branches are left out.</summary>
    private static (List<Message> Messages, bool Complete) ReadActiveBranch(JsonElement record)
    {
        var nodes = new Dictionary<string, JsonElement>();
        if (Get(record, "mapping") is { ValueKind: JsonValueKind.Object } mapping)
        {
            foreach (var node in mapping.EnumerateObject())
            {
                // A node whose name cannot be decoded only matters if the walk needs it, and is then missing.
                if (Name(node) is { } name && !nodes.TryAdd(name, node.Value))
                {
                    nodes[name] = Ambiguous;
                }
            }
        }

        var messages = new List<Message>();
        var visited = new HashSet<string>();
        var complete = true;
        var next = Get(record, "current_node");
        do
        {
            // A missing or unusable node or a cycle ends the walk early.
            if (Id(next) is not { } id || !nodes.TryGetValue(id, out var node) || node.ValueKind != JsonValueKind.Object
                || !visited.Add(id))
            {
                complete = false;
                break;
            }

            var content = Get(node, "message");
            complete &= TryReadMessage(content, out var message);
            if (message is not null)
            {
                messages.Add(message);
            }

            // Only an empty node can be the start without saying so. Elsewhere the rest of the chat may be lost.
            next = Get(node, "parent");
            complete &= next.ValueKind != JsonValueKind.Undefined || IsEmpty(content);
        }
        while (!IsEmpty(next));

        messages.Reverse();
        return (messages, complete);
    }

    /// <summary>
    /// Returns false if the message is damaged or ambiguous, or its role is unfamiliar. The result is null for anything
    /// the user would not see as a message: empty nodes, system and tool events, and hidden messages. A blank message is
    /// returned without text, because its date still shows when the chat was last used.
    /// </summary>
    private static bool TryReadMessage(JsonElement message, out Message? result)
    {
        result = null;
        if (IsEmpty(message))
        {
            return true;
        }

        if (Id(Get(Get(message, "author"), "role")) is not { } role)
        {
            return false;
        }

        if (role is "system" or "developer")
        {
            return true;
        }

        // These decide whether the user sees the message. If one occurs twice, its date may or may not count.
        const string hidden = "is_visually_hidden_from_conversation";
        var metadata = Get(message, "metadata");
        var content = Get(message, "content");
        var parts = Parts(content);
        if (Repeats(message, "metadata", "recipient", "content") || Repeats(metadata, hidden)
            || Repeats(content, "parts", "content_type") || parts.Exists(p => Repeats(p, "content_type")))
        {
            return false;
        }

        if (Get(metadata, hidden).ValueKind == JsonValueKind.True)
        {
            return true;
        }

        switch (role)
        {
            case "tool":
                // Pictures made by ChatGPT arrive as tool results and count as messages (D13).
                parts = parts.Where(IsImage).ToList();
                if (parts.Count == 0)
                {
                    return true;
                }

                break;
            case "user" or "assistant":
                // A message to anyone but "all" is a call to a tool.
                if (Id(Get(message, "recipient")) is not (null or "all"))
                {
                    return true;
                }

                break;
            default:
                return false;
        }

        var text = string.Join("\n", parts.Select(PartText).Where(t => !string.IsNullOrWhiteSpace(t))).Trim();
        result = new Message(role == "user" ? "You" : "ChatGPT", text, Time(Get(message, "create_time")));
        return true;
    }

    private static List<JsonElement> Parts(JsonElement content) =>
        Get(content, "parts") is { ValueKind: JsonValueKind.Array } parts ? [.. parts.EnumerateArray()] : [content];

    private static bool IsImage(JsonElement part) =>
        Text(Get(part, "content_type"))?.Contains("image", StringComparison.OrdinalIgnoreCase) == true;

    private static string PartText(JsonElement part)
    {
        if ((Text(part) ?? Text(Get(part, "text"))) is { } text)
        {
            return text;
        }

        var type = Text(Get(part, "content_type")) ?? "";
        return type switch
        {
            "thoughts" or "reasoning_recap" => "[Reasoning]",
            _ when IsImage(part) => "[Image]",
            _ when type.Contains("audio", StringComparison.OrdinalIgnoreCase) => "[Audio]",
            _ => "[Content that cannot be shown here]"
        };
    }

    /// <summary>
    /// The value of a field, or nothing if it is not there. A field that occurs twice is ambiguous, so it gives a value
    /// that is of the wrong type for every field. Where a wrong type is harmless, check <see cref="Repeats"/> too.
    /// </summary>
    private static JsonElement Get(JsonElement element, string name) =>
        Count(element, name, out var value) > 1 ? Ambiguous : value;

    private static bool Repeats(JsonElement element, params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
        {
            if (Count(element, name, out _) > 1)
            {
                return true;
            }
        }

        return false;
    }

    private static int Count(JsonElement element, string name, out JsonElement last)
    {
        last = default;
        var count = 0;
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (IsNamed(property, name))
                {
                    last = property.Value;
                    count++;
                }
            }
        }

        return count;
    }

    private static bool IsNamed(JsonProperty property, string name)
    {
        try
        {
            return property.NameEquals(name);
        }
        catch (InvalidOperationException)
        {
            // A name that cannot be decoded is not one that the app looks for.
            return false;
        }
    }

    private static bool IsEmpty(JsonElement element) =>
        element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined;

    /// <summary>A nonblank string exactly as written, or null. An ID that cannot be decoded is never repaired.</summary>
    private static string? Id(JsonElement element)
    {
        try
        {
            return element.ValueKind == JsonValueKind.String && element.GetString() is { } value
                && !string.IsNullOrWhiteSpace(value)
                    ? value
                    : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Name(JsonProperty property)
    {
        try
        {
            return property.Name;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A string for display, or null. Damaged characters become replacement characters.</summary>
    private static string? Text(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return element.GetString();
        }
        catch (InvalidOperationException)
        {
            var repaired = EscapePattern().Replace(
                Encoding.UTF8.GetString(JsonMarshal.GetRawUtf8Value(element)),
                m => m.Groups["half"].Success ? @"�" : m.Value);
            return JsonSerializer.Deserialize<string>(repaired);
        }
    }

    /// <summary>Unix seconds. An implausible date such as 1970 is kept as written (D14).</summary>
    private static DateTimeOffset? Time(JsonElement element) =>
        element.ValueKind == JsonValueKind.Number
        && element.TryGetDouble(out var seconds)
        && seconds is >= EarliestUnixSecond and < LatestUnixSecond
            ? DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds * 1000))
            : null;

    // A whole surrogate pair, half of one, or any other escape. The last part keeps a typed "\\ud800" as it is.
    [GeneratedRegex(@"\\u[dD][89abAB][0-9a-fA-F]{2}\\u[dD][c-fC-F][0-9a-fA-F]{2}|(?<half>\\u[dD][89a-fA-F][0-9a-fA-F]{2})|\\.")]
    private static partial Regex EscapePattern();

    private sealed record Message(string Speaker, string Text, DateTimeOffset? Sent);
}
