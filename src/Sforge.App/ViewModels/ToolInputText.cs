using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>
/// A tool's input as something to read (readable-input): the shapes of Edit, Write and NotebookEdit, and every other
/// tool field by field. Nothing of an input is left out: what has no place of its own is a field below.
/// </summary>
internal static class ToolInputText
{
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The command of a Bash or PowerShell call; null when its input has none.</summary>
    public static string? Command(string toolName, JsonElement input) =>
        ConversationText.IsShell(toolName) ? Text(input, "command") : null;

    /// <summary>The agent's description of a command; null without one (description-optional).</summary>
    public static string? Description(string toolName, JsonElement input) =>
        Command(toolName, input) is not null && Text(input, "description") is { } text && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    private static string Json(JsonElement input) => JsonSerializer.Serialize(input, Readable);

    /// <summary>What the card shows besides a command; null when there is nothing else.</summary>
    public static PermissionContent? Read(string toolName, JsonElement input, string? workingDirectory, Localizer localizer)
    {
        if (input.ValueKind == JsonValueKind.Undefined)
        {
            return null;
        }

        if (Command(toolName, input) is not null)
        {
            // A command may carry more than its text, such as a switch that turns a protection off.
            var rest = Fields(input, "command", Text(input, "description") is null ? "command" : "description");
            return rest.Count == 0 ? null : new PermissionContent(PermissionContentKind.Fields, null, null, null, [], rest);
        }

        return toolName switch
        {
            "Edit" => Edit(input, workingDirectory, localizer),
            "Write" => Write(input, workingDirectory, localizer),
            "NotebookEdit" => Notebook(input, workingDirectory, localizer),
            _ when ConversationText.IsShell(toolName) => null,
            _ when input.ValueKind == JsonValueKind.Object && input.EnumerateObject().Any() =>
                new PermissionContent(PermissionContentKind.Fields, null, null, null, [], Fields(input)),
            _ => null,
        } ?? new PermissionContent(PermissionContentKind.Raw, null, null, localizer.Get("inbox.permission.raw"), Plain(Json(input)), []);
    }

    private static PermissionContent? Edit(JsonElement input, string? workingDirectory, Localizer localizer)
    {
        if (Text(input, "file_path") is not { } path || Text(input, "old_string") is not { } before || Text(input, "new_string") is not { } after)
        {
            return null;
        }

        var hasReplaceAll = input.TryGetProperty("replace_all", out var replaceAll);
        if (hasReplaceAll && replaceAll.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return null;
        }

        var lines = Changes(before, after);
        var summary = localizer.Format(
            "inbox.permission.lines.edit", lines.Count(l => l.Kind == PermissionLineKind.Removed), lines.Count(l => l.Kind == PermissionLineKind.Added));
        return new PermissionContent(
            PermissionContentKind.Edit,
            localizer.Get("inbox.permission.act.edit"),
            Shown(path, workingDirectory),
            hasReplaceAll && replaceAll.GetBoolean() ? $"{summary} · {localizer.Get("inbox.permission.replaceAll")}" : summary,
            lines,
            Fields(input, "file_path", "old_string", "new_string", "replace_all"));
    }

    private static PermissionContent? Write(JsonElement input, string? workingDirectory, Localizer localizer)
    {
        if (Text(input, "file_path") is not { } path || Text(input, "content") is not { } content)
        {
            return null;
        }

        var lines = Plain(content);
        return new PermissionContent(
            PermissionContentKind.Write,
            localizer.Get("inbox.permission.act.write"),
            Shown(path, workingDirectory),
            localizer.Format("inbox.permission.lines.write", lines.Count),
            lines,
            Fields(input, "file_path", "content"));
    }

    private static PermissionContent? Notebook(JsonElement input, string? workingDirectory, Localizer localizer)
    {
        if (Text(input, "notebook_path") is not { } path || Text(input, "cell_id") is not { } cell || Text(input, "new_source") is not { } source)
        {
            return null;
        }

        var lines = Plain(source);
        return new PermissionContent(
            PermissionContentKind.Notebook,
            localizer.Get("inbox.permission.act.notebook"),
            Shown(path, workingDirectory),
            localizer.Format("inbox.permission.lines.notebook", lines.Count, cell),
            lines,
            Fields(input, "notebook_path", "cell_id", "new_source"));
    }

    // The lines that both texts start and end with show once (content-layout). They are compared as they are, so a change
    // of the line ends alone, or of a line break at the end, still shows as a change.
    private static List<PermissionLine> Changes(string before, string after)
    {
        var (old, now) = (Split(before), Split(after));
        var most = Math.Min(old.Length, now.Length);
        var head = 0;
        while (head < most && old[head] == now[head])
        {
            head++;
        }

        var tail = 0;
        while (tail < most - head && old[^(tail + 1)] == now[^(tail + 1)])
        {
            tail++;
        }

        List<PermissionLine> lines =
        [
            .. old[..head].Select(t => Line(PermissionLineKind.Same, t)),
            .. old[head..^tail].Select(t => Line(PermissionLineKind.Removed, t)),
            .. now[head..^tail].Select(t => Line(PermissionLineKind.Added, t)),
            .. old[^tail..].Select(t => Line(PermissionLineKind.Same, t)),
        ];

        // A line break at the end of both is not a line.
        if (lines is [.., { Kind: PermissionLineKind.Same, Text: "" }])
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    private static List<PermissionLine> Plain(string text) =>
        [.. Split(text.EndsWith('\n') ? text[..^1] : text).Select(t => Line(PermissionLineKind.Same, t))];

    private static PermissionLine Line(PermissionLineKind kind, string text) => new(kind, text.TrimEnd('\r'));

    private static string[] Split(string text) => text.Length == 0 ? [] : text.Split('\n');

    // Relative below the session's folder, and the full path outside of it, also of one that leaves it with "..".
    private static string Shown(string path, string? workingDirectory)
    {
        if (workingDirectory is null || !Path.IsPathFullyQualified(workingDirectory) || path.Contains('\0', StringComparison.Ordinal))
        {
            return path;
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(workingDirectory)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(path, root);
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && full.Length > root.Length ? full[root.Length..] : full;
    }

    private static List<PermissionField> Fields(JsonElement input, params string[] placed) =>
        [.. input.EnumerateObject().Where(p => !placed.Contains(p.Name)).Select(p => new PermissionField(p.Name, Value(p.Value)))];

    private static string Value(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : Json(value);

    private static string? Text(JsonElement input, string name) =>
        input.ValueKind == JsonValueKind.Object && input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
