using System.IO;
using System.Text.Json;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Mentions;
using Sforge.App.Core.Messages;
using Sforge.App.Core.Permissions;

namespace Sforge.App.ViewModels;

/// <summary>The texts of a conversation's entries, and of a permission card wherever it shows (permission-card-shared).</summary>
internal static class ConversationText
{
    private const int CouldNotStart = -1;

    /// <summary>
    /// True for a claude that never ran; its "output" is the app's own reason. A claude that another program ended has the
    /// same exit code, so without a reason it is one that ran.
    /// </summary>
    internal static bool IsStartFailure(int exitCode, string? output) => exitCode == CouldNotStart && !string.IsNullOrWhiteSpace(output);

    /// <param name="state">Has the begun answers of a question that waits.</param>
    /// <param name="sessionId">Whose entry it is.</param>
    /// <param name="repositories">What the marked files of a message are named by, the agent's own repository first.</param>
    /// <param name="agents">The agents whose rows lead to their conversations; empty where none can be opened.</param>
    /// <param name="sender">Who writes to the agent whose conversation it is; null for the developer.</param>
    public static EntryView Entry(
        TranscriptEntry entry, Localizer localizer, HubState state, Guid sessionId, IReadOnlyList<MentionRepository> repositories,
        IReadOnlyList<AgentRun> agents, string? sender = null) => entry switch
    {
        DeveloperMessage message => Sent(message, SentMessage.Of(message.Text, repositories), localizer, sessionId) with
        {
            SenderText = sender is null ? null : localizer.Format("chat.agent.brief", sender),
        },
        AgentMessage message => new(entry.Id, EntryKind.Agent, message.Text),
        ToolCallEntry tool when agents.LastOrDefault(r => r.ToolUseId == tool.ToolUseId) is { } run => Agent(tool, run, localizer),
        ToolCallEntry tool => Tool(tool, localizer),
        PermissionEntry { Ask.Questions: { } questions } asked => Asked(asked, questions, localizer, state),
        PermissionEntry { Outcome: PermissionOutcome.Waiting or PermissionOutcome.Refused } prompt => Prompt(prompt, localizer, state),
        PermissionEntry prompt => new(entry.Id, EntryKind.Line, Answer(prompt, localizer), DataId: "perm-answer-" + prompt.Ask.RequestId),
        PermissionModeEntry changed =>
            new(entry.Id, EntryKind.Line, localizer.Format("chat.mode.changed", ModeName(changed.Mode, localizer)), DataId: "chat-mode-line"),
        TurnEndEntry { Error: { } error } => new(entry.Id, EntryKind.Failure, localizer.Get("chat.turn.failed"), error),
        TurnEndEntry { Interrupted: true } => new(entry.Id, EntryKind.Line, localizer.Get("chat.turn.interrupted")),
        TurnEndEntry => new(entry.Id, EntryKind.Line, localizer.Get("chat.turn.end"), At: entry.At),
        SessionFailedEntry failed when IsStartFailure(failed.ExitCode, failed.StdErrTail) =>
            new(entry.Id, EntryKind.Failure, localizer.Format("chat.startFailed", failed.StdErrTail!)),
        SessionFailedEntry failed => Failed(failed, localizer),
        _ => throw new ArgumentException($"The conversation does not know the entry {entry.GetType().Name}.", nameof(entry)),
    };

    private static EntryView Sent(DeveloperMessage message, SentMessage sent, Localizer localizer, Guid sessionId) => new(message.Id, EntryKind.Me, sent.Text)
    {
        Whole = sent.Whole == sent.Text ? null : sent.Whole,
        Mentions = sent.Mentions.Count == 0 ? null : [.. sent.Mentions.Select((m, i) => new SentMentionView(m.Start, m.Length, new SentPart(sessionId, message.Id, SentPartKind.Mention, i).ToString()))],
        Attachments = sent.Attachments.Count == 0 ? null : [.. sent.Attachments.Select((a, i) => new SentAttachmentView(
            new SentPart(sessionId, message.Id, SentPartKind.Attachment, i).ToString(),
            SentMessage.NameOf(sent.Attachments, i, localizer),
            FolderOf(a.Path),
            a.Kind == AttachmentKind.Image ? localizer.Format("chat.attachment.open", SentMessage.NameOf(sent.Attachments, i, localizer)) : localizer.Format("chat.attachment.show", a.Path),
            IsPicture: a.Kind == AttachmentKind.Image,
            IsMissing: a.Kind == AttachmentKind.Image && !File.Exists(a.Path)))],
    };

    // …\sforge-app\docs of C:\Work\sforge-app\docs\palette.md.
    private static string FolderOf(string path)
    {
        var folders = (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)) ?? path).Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        return folders.Length <= 2 ? string.Join(Path.DirectorySeparatorChar, folders) : "…" + Path.DirectorySeparatorChar + string.Join(Path.DirectorySeparatorChar, folders[^2..]);
    }

    /// <summary>
    /// The card of a prompt; <paramref name="isRefused"/> once the developer's answer came too late (refused-permission):
    /// then it says what was not answered, and nothing about whether to allow it.
    /// </summary>
    public static PermissionView Permission(PermissionAsked ask, Localizer localizer, bool isRefused = false)
    {
        var risky = ask.Risk == PermissionRisk.Risky && !isRefused;
        var isUnchecked = ask.Risk == PermissionRisk.Unchecked && !isRefused;
        var reasons = isRefused ? null : GuardReasonText.Read(ask, localizer);
        var rule = risky || isRefused ? null : ask.SessionRule?.Text;
        var command = ToolInputText.Command(ask.ToolName, ask.Input);
        return new PermissionView(
            ask.RequestId,
            localizer.Get(isRefused ? "inbox.permission.withdrawn" : risky ? "inbox.permission.risky" : "inbox.permission.normal"),
            localizer.Format("inbox.permission.tool", ask.ToolName),
            command ?? (ask.Input.ValueKind == JsonValueKind.Undefined ? string.Empty : ask.Input.GetRawText()),
            reasons is null ? null : string.Join("\n", reasons.SelectMany(r => r.Originals.Prepend(r.Text))),
            IsRisky: risky,
            IsDenyDefault: risky,
            localizer.Get(risky ? "inbox.permission.allowAnyway" : "inbox.permission.allowOnce"),
            rule is null ? null : localizer.Format("inbox.permission.allowSession", rule),
            rule,
            command is not null)
        {
            IsUnchecked = isUnchecked,
            NoticeText = isUnchecked ? localizer.Get("inbox.permission.uncheckedNotice") : null,
            Reasons = reasons,
            DescriptionText = ToolInputText.Description(ask.ToolName, ask.Input),
            Content = ToolInputText.Read(ask.ToolName, ask.Input, ask.WorkingDirectory, localizer),
            SendErrorText = isRefused ? localizer.Get("inbox.permission.notSent") : null,
        };
    }

    /// <summary>A subagent's name without its plugin prefix, as the workspace banner and the typing line show it (subagent-name).</summary>
    public static string SubagentName(RunningSubagent subagent) => NameOf(subagent.Name);

    private static string NameOf(string agentType) => agentType[(agentType.LastIndexOf(':') + 1)..];

    /// <summary>
    /// Who waits for which background command, and how many more wait, as the workspace banner and the typing line show it:
    /// the subagents, then the lead; null while a subagent works or when nobody waits (waiting-text decision).
    /// </summary>
    public static string? Waits(IReadOnlyList<RunningSubagent> subagents, IReadOnlyList<BackgroundCommand> commands, Localizer localizer)
    {
        if (subagents.Any(s => s.WaitsFor is null) || subagents.Count + commands.Count == 0)
        {
            return null;
        }

        var more = subagents.Count + commands.Count - 1;
        if (subagents.Count > 0)
        {
            var (name, command) = (SubagentName(subagents[0]), subagents[0].WaitsFor!);
            return more == 0 ? localizer.Format("chat.waits.subagent", name, command) : localizer.Format("chat.waits.subagentMore", name, command, more);
        }

        return more == 0
            ? localizer.Format("chat.waits.agent", commands[0].Description)
            : localizer.Format("chat.waits.agentMore", commands[0].Description, more);
    }

    /// <summary>The name of a permission mode as the mode button and its menu show it.</summary>
    public static string ModeName(PermissionMode mode, Localizer localizer) => localizer.Get("chat.mode." + mode.ToCliValue());

    /// <summary>The one-line detail of a permission mode in its menu.</summary>
    public static string ModeDetail(PermissionMode mode, Localizer localizer) => localizer.Get("chat.mode." + mode.ToCliValue() + ".detail");

    // failure-last-line: the last line, and the whole kept output behind it.
    private static EntryView Failed(SessionFailedEntry failed, Localizer localizer)
    {
        var last = FailureOutputViewModel.LastLineOf(failed.StdErrTail);
        return new(failed.Id, EntryKind.Failure, localizer.Format("inbox.failed.detail", failed.ExitCode), FailureOutputViewModel.OutputOf(failed.StdErrTail))
        {
            LastLine = last,
            NoOutputText = last is null ? localizer.Get("failure.none") : null,
        };
    }

    // The row that says that an agent or a background command was started, and how it ended, with the way to it.
    private static EntryView Agent(ToolCallEntry tool, AgentRun run, Localizer localizer)
    {
        var name = run.IsCommand ? localizer.Get("stage.command") : NameOf(run.Name);
        var said = run.End == AgentRunEnd.Done
            ? run.Conversation.Entries.OfType<AgentMessage>().LastOrDefault(m => m.IsComplete)?.Text.Split('\n').Reverse().Select(LastLine.PlainText).FirstOrDefault(l => l.Any(char.IsLetterOrDigit))
            : null;
        var text = run.End switch
        {
            null => localizer.Format(run.IsCommand ? "chat.agent.startedCommand" : "chat.agent.started", name, run.Task),
            AgentRunEnd.StoppedByDeveloper => localizer.Format("chat.agent.stoppedByYou", name, run.Task),
            AgentRunEnd.Done when said is not null => localizer.Format("chat.agent.said", name, run.Task, said),
            var end => localizer.Format("chat.agent.ended", name, run.Task, localizer.Get(end switch
            {
                AgentRunEnd.Done => "stage.row.done",
                AgentRunEnd.Failed => "stage.row.failed",
                _ => "stage.row.stopped",
            })),
        };
        return new(tool.Id, EntryKind.Tool, text, Tone: run.End switch { null => EntryTone.Busy, AgentRunEnd.Failed => EntryTone.Bad, _ => EntryTone.Good })
        {
            Agent = new AgentLinkView(run.ToolUseId, localizer.Get(run.IsCommand ? "stage.act.output" : "stage.act.chat")),
            AgentName = name,
        };
    }

    private static EntryView Tool(ToolCallEntry tool, Localizer localizer)
    {
        var (result, tone) = tool.State switch
        {
            ToolCallState.Running => ("chat.tool.running", EntryTone.Busy),
            ToolCallState.Done => (tool.Name == AskUserQuestion.ToolName ? "chat.ask.toolAnswered" : "chat.tool.done", EntryTone.Good),
            _ => (tool.Name == AskUserQuestion.ToolName ? "chat.ask.toolWithdrawn" : "chat.tool.failed", EntryTone.Bad),
        };
        return new(tool.Id, EntryKind.Tool, ToolLine(tool.Name, tool.Argument), tool.Output, localizer.Get(result), tone,
            Argument: tool.Argument, IsCommand: IsShell(tool.Name), IsDetailCut: tool.IsOutputCut);
    }

    // The tools whose argument is a command to run (argument-copy decision).
    internal static bool IsShell(string toolName) => toolName is "Bash" or "PowerShell";

    private static string ToolLine(string name, string? argument) => argument is null ? name : $"{name} {argument}";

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

    private static EntryView Prompt(PermissionEntry prompt, Localizer localizer, HubState state)
    {
        var card = Permission(prompt.Ask, localizer, prompt.Outcome == PermissionOutcome.Refused) with
        {
            DenyReason = state.DenyReasons.GetValueOrDefault(prompt.Ask.RequestId),
        };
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
}
