using System.Text.Json;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;

namespace Sforge.App.ViewModels;

/// <summary>The texts of a conversation's entries, and of a permission card wherever it shows (permission-card-shared).</summary>
internal static class ConversationText
{
    private const int CouldNotStart = -1;

    public static EntryView Entry(TranscriptEntry entry, Localizer localizer) => entry switch
    {
        DeveloperMessage message => new(entry.Id, EntryKind.Me, message.Text),
        AgentMessage message => new(entry.Id, EntryKind.Agent, message.Text),
        ToolCallEntry tool => Tool(tool, localizer),
        PermissionEntry { Outcome: PermissionOutcome.Waiting } prompt => Prompt(prompt, localizer),
        PermissionEntry prompt => new(entry.Id, EntryKind.Line, Answer(prompt, localizer)),
        TurnEndEntry { Error: { } error } => new(entry.Id, EntryKind.Failure, localizer.Get("chat.turn.failed"), error),
        TurnEndEntry { Interrupted: true } => new(entry.Id, EntryKind.Line, localizer.Get("chat.turn.interrupted")),
        TurnEndEntry => new(entry.Id, EntryKind.Line, localizer.Get("chat.turn.end"), At: entry.At),
        SessionFailedEntry { ExitCode: CouldNotStart } failed =>
            new(entry.Id, EntryKind.Failure, localizer.Format("chat.startFailed", failed.StdErrTail ?? string.Empty)),
        SessionFailedEntry failed =>
            new(entry.Id, EntryKind.Failure, localizer.Format("inbox.failed.detail", failed.ExitCode), failed.StdErrTail),
        _ => throw new ArgumentException($"The conversation does not know the entry {entry.GetType().Name}.", nameof(entry)),
    };

    public static PermissionView Permission(PermissionAsked ask, Localizer localizer)
    {
        var risky = ask.Risk == PermissionRisk.Risky;
        var reasons = ask.Findings.Select(f => f.Reason).Where(r => !string.IsNullOrWhiteSpace(r)).ToList();
        var reason = reasons.Count > 0 ? string.Join(" ", reasons) : ask.Note;
        return new PermissionView(
            ask.RequestId,
            localizer.Get(risky ? "inbox.permission.risky" : "inbox.permission.normal"),
            localizer.Format("inbox.permission.tool", ask.ToolName),
            Command(ask.Input),
            string.IsNullOrWhiteSpace(reason) ? null : localizer.Format("inbox.permission.reason", reason),
            IsRisky: risky,
            IsDenyDefault: risky,
            localizer.Get(risky ? "inbox.permission.allowAnyway" : "inbox.permission.allowOnce"));
    }

    private static EntryView Tool(ToolCallEntry tool, Localizer localizer)
    {
        var (result, tone) = tool.State switch
        {
            ToolCallState.Running => ("chat.tool.running", EntryTone.Busy),
            ToolCallState.Done => ("chat.tool.done", EntryTone.Good),
            _ => ("chat.tool.failed", EntryTone.Bad),
        };
        var text = tool.Argument is { } argument ? $"{tool.Name} {argument}" : tool.Name;
        return new(tool.Id, EntryKind.Tool, text, tool.Output, localizer.Get(result), tone);
    }

    private static EntryView Prompt(PermissionEntry prompt, Localizer localizer)
    {
        var card = Permission(prompt.Ask, localizer);
        return new(prompt.Id, EntryKind.Permission, card.KindText, Permission: card);
    }

    private static string Answer(PermissionEntry prompt, Localizer localizer) => prompt.Outcome switch
    {
        PermissionOutcome.Allowed => localizer.Get("chat.permission.allowed"),
        PermissionOutcome.Denied => localizer.Format(
            "chat.permission.denied", string.IsNullOrWhiteSpace(prompt.Reason) ? localizer.Get("chat.permission.noReason") : prompt.Reason),
        _ => localizer.Get("chat.permission.withdrawn"),
    };

    private static string Command(JsonElement input) =>
        input.ValueKind == JsonValueKind.Object
        && input.TryGetProperty("command", out var command)
        && command.ValueKind == JsonValueKind.String
            ? command.GetString() ?? string.Empty
            : input.ValueKind == JsonValueKind.Undefined ? string.Empty : input.GetRawText();
}
