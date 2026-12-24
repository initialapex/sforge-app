using System.Text.Json;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;

namespace Sforge.App.ViewModels;

/// <summary>The texts of a conversation's entries, and of a permission card wherever it shows (permission-card-shared).</summary>
internal static class ConversationText
{
    private const int CouldNotStart = -1;

    /// <param name="state">Has the begun answers of a question that waits.</param>
    public static EntryView Entry(TranscriptEntry entry, Localizer localizer, HubState state) => entry switch
    {
        // first-message-request-only: the forge command and instruction ahead of a new task's request are for the agent.
        DeveloperMessage message => new(entry.Id, EntryKind.Me, NewTaskPrompt.RequestOf(message.Text)),
        AgentMessage message => new(entry.Id, EntryKind.Agent, message.Text),
        ToolCallEntry tool => Tool(tool, localizer),
        PermissionEntry { Ask.Questions: { } questions } asked => Asked(asked, questions, localizer, state),
        PermissionEntry { Outcome: PermissionOutcome.Waiting } prompt => Prompt(prompt, localizer),
        PermissionEntry prompt => new(entry.Id, EntryKind.Line, Answer(prompt, localizer), DataId: "perm-answer-" + prompt.Ask.RequestId),
        PermissionModeEntry changed =>
            new(entry.Id, EntryKind.Line, localizer.Format("chat.mode.changed", ModeName(changed.Mode, localizer)), DataId: "chat-mode-line"),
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
        var rule = risky ? null : ask.SessionRule?.Text;
        return new PermissionView(
            ask.RequestId,
            localizer.Get(risky ? "inbox.permission.risky" : "inbox.permission.normal"),
            localizer.Format("inbox.permission.tool", ask.ToolName),
            Command(ask.Input),
            string.IsNullOrWhiteSpace(reason) ? null : localizer.Format("inbox.permission.reason", reason),
            IsRisky: risky,
            IsDenyDefault: risky,
            localizer.Get(risky ? "inbox.permission.allowAnyway" : "inbox.permission.allowOnce"),
            rule is null ? null : localizer.Format("inbox.permission.allowSession", rule),
            rule,
            IsShell(ask.ToolName));
    }

    /// <summary>A subagent's name without its plugin prefix, as the workspace banner and the typing line show it (subagent-name).</summary>
    public static string SubagentName(RunningSubagent subagent) => subagent.Name[(subagent.Name.LastIndexOf(':') + 1)..];

    /// <summary>The name of a permission mode as the mode button and its menu show it.</summary>
    public static string ModeName(PermissionMode mode, Localizer localizer) => localizer.Get("chat.mode." + mode.ToCliValue());

    /// <summary>The one-line detail of a permission mode in its menu.</summary>
    public static string ModeDetail(PermissionMode mode, Localizer localizer) => localizer.Get("chat.mode." + mode.ToCliValue() + ".detail");

    private static EntryView Tool(ToolCallEntry tool, Localizer localizer)
    {
        var (result, tone) = tool.State switch
        {
            ToolCallState.Running => ("chat.tool.running", EntryTone.Busy),
            ToolCallState.Done => (tool.Name == AskUserQuestion.ToolName ? "chat.ask.toolAnswered" : "chat.tool.done", EntryTone.Good),
            _ => (tool.Name == AskUserQuestion.ToolName ? "chat.ask.toolWithdrawn" : "chat.tool.failed", EntryTone.Bad),
        };
        return new(tool.Id, EntryKind.Tool, ToolLine(tool.Name, tool.Argument), Detail(tool, localizer), localizer.Get(result), tone,
            Argument: tool.Argument, IsCommand: IsShell(tool.Name), IsDetailCut: tool.IsOutputCut);
    }

    // The tools whose argument is a command to run (argument-copy decision).
    private static bool IsShell(string toolName) => toolName is "Bash" or "PowerShell";

    // The steps of the subagent an Agent call started, one line each, above the call's own output (fold-shape decision).
    private static string? Detail(ToolCallEntry tool, Localizer localizer)
    {
        if (tool.Steps.IsEmpty)
        {
            return tool.Output;
        }

        var lines = tool.Steps.Select(s => s.Text is { } text ? FirstLine(text) : $"{ToolLine(s.Name, s.Argument)} · {StateText(s.State, localizer)}");
        return string.Join("\n", tool.Output is { } output ? [.. lines, output] : lines);
    }

    private static string ToolLine(string? name, string? argument) => argument is null ? name ?? string.Empty : $"{name} {argument}";

    private static string StateText(ToolCallState? state, Localizer localizer) => localizer.Get(state switch
    {
        ToolCallState.Done => "chat.tool.done",
        ToolCallState.Failed => "chat.tool.failed",
        _ => "chat.tool.running",
    });

    private static string FirstLine(string text) => text.Split('\n', 2)[0].TrimEnd('\r');

    // An AskUserQuestion prompt (ask-mockup): the question card while it waits, 你回答了 (app 已替你回答 … when the app
    // answered it) with each answer once answered, and 這些問題已取消 once withdrawn or denied. That line keeps the answers
    // that were begun until the developer closes them (cancelled-kept).
    private static EntryView Asked(PermissionEntry prompt, IReadOnlyList<AskQuestion> questions, Localizer localizer, HubState state)
    {
        var request = prompt.Ask.RequestId;
        switch (prompt.Outcome)
        {
            case PermissionOutcome.Waiting:
                var title = localizer.Format("ask.title", questions.Count);
                return new(prompt.Id, EntryKind.Ask, title, Ask: WaitingCard(AskCard(request, title, questions, null), prompt.Ask, questions, localizer, state));
            case PermissionOutcome.Allowed when prompt.Answers is { } answers:
                // The app's own answer reads as the workshop's receipt: app 已替你回答 <header> 卡 (receipt).
                var answered = prompt.ByApp
                    ? localizer.Format("detailCard.answeredByApp", questions.Count > 0 ? questions[0].Header : string.Empty)
                    : localizer.Get("chat.ask.answered");
                return new(prompt.Id, EntryKind.Answered, answered, DataId: "ask-answered-" + request, Ask: AskCard(request, answered, questions, answers));
            default:
                return new(prompt.Id, EntryKind.Line, localizer.Get("chat.ask.withdrawn"), At: prompt.At, DataId: "ask-withdrawn-" + request,
                    Ask: state.CancelledQuestions.FirstOrDefault(c => c.Ask.RequestId == request) is { } kept ? CancelledCard(kept, questions, localizer) : null);
        }
    }

    private static AskView AskCard(string request, string title, IReadOnlyList<AskQuestion> questions, IReadOnlyDictionary<string, string>? answers) =>
        new(request, title, [.. questions.Select(q => new AskQuestionView(
            q.Header,
            q.Question,
            q.MultiSelect,
            [.. q.Options.Select(o => new AskOptionView(o.Label, o.Description))],
            answers is not null && answers.TryGetValue(q.Question, out var answer) ? answer : null))]);

    private static AskView CancelledCard(CancelledQuestions kept, IReadOnlyList<AskQuestion> questions, Localizer localizer)
    {
        var card = AskCard(kept.Ask.RequestId, localizer.Get("ask.cancelled"), questions, null);
        return card with
        {
            Questions =
            [
                .. card.Questions.Select((question, index) => question with
                {
                    Answer = DecisionTexts.PickText(DecisionFormat.Of(questions[index]), kept.Draft.Picks[index], localizer),
                }),
            ],
        };
    }

    // What the card shows while it waits: the same content and the same draft as on the workshop (drafts-in-hub).
    private static AskView WaitingCard(AskView card, PermissionAsked ask, IReadOnlyList<AskQuestion> questions, Localizer localizer, HubState state)
    {
        var draft = state.QuestionDrafts.GetValueOrDefault(ask.RequestId);
        var contents = questions.Select(DecisionFormat.Of).ToList();
        var background = contents.Exists(c => c.Cause is null) ? QuestionBackground.Of(state, ask.SessionId, ask.RequestId) : null;
        return card with
        {
            Questions =
            [
                .. card.Questions.Select((question, index) => question with
                {
                    Content = ContentOf(contents[index], background, localizer),
                    Draft = draft?.Picks[index] is { } pick && pick != QuestionPick.None ? new AskDraftView(pick.Options, pick.Other) : null,
                }),
            ],
            Countdown = draft?.Countdown is { } countdown
                ? new AskCountdownView(
                    localizer.Format("ask.willSend", DecisionTexts.PickText(contents[0], draft.Picks[0], localizer) ?? string.Empty),
                    countdown.EndsAt,
                    countdown.HeldAt is { } held ? (int)Math.Ceiling(held.TotalSeconds) : null)
                : null,
            SendErrorText = draft?.SendError is { } error ? localizer.Format("ask.sendError", localizer.Get(error)) : null,
        };
    }

    private static AskContentView ContentOf(DecisionContent content, string? background, Localizer localizer) => new(
        content.Question,
        [.. content.Options.Select((o, index) => new AskOptionContentView(o.Label, o.Pros, o.Cons, o.Description, content.Recommended == index, o.Preview))])
    {
        Cause = content.Cause,
        Background = content.Cause is null ? background : null,
        Why = content.Why,
        RecommendText = content.RecommendText,
        RecommendNote = content.RecommendText is null ? null : localizer.Get("decision.severalRecommended"),
        HintText = content.IsUnread ? localizer.Get("decision.unread") : null,
    };

    private static EntryView Prompt(PermissionEntry prompt, Localizer localizer)
    {
        var card = Permission(prompt.Ask, localizer);
        return new(prompt.Id, EntryKind.Permission, card.KindText, Permission: card);
    }

    private static string Answer(PermissionEntry prompt, Localizer localizer) => prompt.Outcome switch
    {
        PermissionOutcome.Allowed when prompt.AllowedRule is { } rule => localizer.Format("chat.permission.allowedSession", rule.Text),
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
