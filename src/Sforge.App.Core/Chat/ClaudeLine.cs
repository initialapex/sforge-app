using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sforge.App.Core.Chat;

/// <summary>
/// Reads the JSON lines of Claude Code: its stream and its transcripts write messages in the same shape. A property that
/// is missing or of another type reads as null.
/// </summary>
internal static partial class ClaudeLine
{
    // What Claude Code itself writes as a message of the user: nobody told the agent that.
    private static readonly string[] OwnTexts = ["<task-notification>", "<local-command-", "[Request interrupted by user"];

    public static JsonElement? PropertyOf(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;

    public static string? StringOf(JsonElement element, string name) =>
        PropertyOf(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public static bool BoolOf(JsonElement element, string name) =>
        PropertyOf(element, name) is { ValueKind: JsonValueKind.True };

    public static IEnumerable<JsonElement> ContentBlocks(JsonElement line) =>
        PropertyOf(line, "message") is { } message && PropertyOf(message, "content") is { ValueKind: JsonValueKind.Array } content
            ? content.EnumerateArray().Where(b => b.ValueKind == JsonValueKind.Object)
            : [];

    /// <summary>The structured result beside a tool result; the stream and the transcripts name it differently.</summary>
    public static JsonElement? ResultOf(JsonElement line) =>
        (PropertyOf(line, "tool_use_result") ?? PropertyOf(line, "toolUseResult")) is { ValueKind: JsonValueKind.Object } result ? result : null;

    /// <summary>The texts and tool calls of an <c>assistant</c> line, in order.</summary>
    public static IEnumerable<ChatEvent> AssistantEvents(JsonElement line, Guid session, string? parent)
    {
        foreach (var block in ContentBlocks(line))
        {
            switch (StringOf(block, "type"))
            {
                case "text" when StringOf(block, "text") is { } text:
                    yield return new AssistantText(session, text) { ParentToolUseId = parent };
                    break;
                case "tool_use":
                    var input = PropertyOf(block, "input")?.Clone() ?? default;
                    yield return new ToolCalled(session, StringOf(block, "id") ?? string.Empty, StringOf(block, "name") ?? string.Empty, input) { ParentToolUseId = parent };
                    break;
            }
        }
    }

    /// <summary>What somebody told the agent in a <c>user</c> line; nothing for the texts that Claude Code adds itself.</summary>
    public static IEnumerable<UserText> UserTexts(JsonElement line, Guid session, string? parent)
    {
        if (BoolOf(line, "isMeta") || BoolOf(line, "isSynthetic") || BoolOf(line, "isCompactSummary"))
        {
            return [];
        }

        var texts = PropertyOf(line, "message") is { } message && StringOf(message, "content") is { } whole
            ? [whole]
            : ContentBlocks(line).Where(b => StringOf(b, "type") == "text").Select(b => StringOf(b, "text")).OfType<string>();
        return texts
            .Where(t => !string.IsNullOrWhiteSpace(t) && !OwnTexts.Any(own => t.TrimStart().StartsWith(own, StringComparison.Ordinal)))
            .Select(t => new UserText(session, AsTyped(t)) { ParentToolUseId = parent });
    }

    /// <summary>A tool result's content is a string or a list of blocks, of which the text blocks are joined.</summary>
    public static string ToolResultText(JsonElement block) =>
        PropertyOf(block, "content") switch
        {
            { ValueKind: JsonValueKind.String } text => text.GetString() ?? string.Empty,
            { ValueKind: JsonValueKind.Array } blocks => string.Join(
                "\n",
                blocks.EnumerateArray().Where(b => b.ValueKind == JsonValueKind.Object && StringOf(b, "type") == "text").Select(b => StringOf(b, "text"))),
            _ => string.Empty,
        };

    /// <summary>The text between two marks, trimmed; null when one of them is missing.</summary>
    public static string? Between(string text, string open, string close)
    {
        var start = text.IndexOf(open, StringComparison.Ordinal);
        var end = start < 0 ? -1 : text.IndexOf(close, start + open.Length, StringComparison.Ordinal);
        return end < 0 ? null : text[(start + open.Length)..end].Trim();
    }

    // Claude Code writes a slash command in tags; the developer typed "/name arguments".
    private static string AsTyped(string text) =>
        CommandTags().IsMatch(text) && Between(text, "<command-name>", "</command-name>") is { } name
            ? $"{name} {Between(text, "<command-args>", "</command-args>")}".TrimEnd()
            : text;

    [GeneratedRegex(@"^\s*<command-(name|message)>")]
    private static partial Regex CommandTags();
}
