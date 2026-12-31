using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;

namespace Sforge.App.ViewModels;

/// <summary>What the status sentence is about, which picks its mark and its colors.</summary>
public enum StageKind
{
    Idle,
    Running,
    Need,

    /// <summary>The lead ended its turn by itself.</summary>
    Stopped,
    Limit,
    Crashed,
    Closed,
}

/// <summary>One phase of the workspace, or the manual checks after 驗證 (<see cref="IsYourTurn"/>).</summary>
/// <param name="IsCurrent">Where the work is: bold and underlined.</param>
public sealed record StagePhase(string Text, bool IsCurrent, bool IsYourTurn = false);

/// <summary>The one line about what works behind a question (working-under-need decision).</summary>
/// <param name="AgentId">The agent whose conversation the link opens; null when several work.</param>
public sealed record StageAlso(string Text, string? TimeText, string? AgentId, string? ShowText);

/// <summary>What the last verification found, or an agent that failed.</summary>
public sealed record StageResult(string AgentId, bool IsGood, string Text, string? MoreText);

/// <summary>What a row of the list shows of its agent.</summary>
public sealed record StageRow(string Name, string Task, string SpokenName)
{
    /// <summary><see cref="SpokenName"/> with the whole task.</summary>
    public string? ToolTipText { get; init; }

    public bool IsRunning { get; init; }

    public bool NeedsYou { get; init; }

    public bool IsFailed { get; init; }

    public string? Source { get; init; }

    /// <summary>等你允許, or how it ended when that is no success.</summary>
    public string? StateText { get; init; }

    /// <summary>"⧗ 等指令 3 分" or "◷ 沒動靜 12 分".</summary>
    public string? Label { get; init; }

    public bool IsQuiet { get; init; }

    /// <summary>What an ended agent said last.</summary>
    public string? EndText { get; init; }

    public string TimeText { get; init; } = string.Empty;

    /// <summary>目前顯示 for the one whose conversation is open; null otherwise.</summary>
    public string? CurrentText { get; init; }

    public bool IsCurrent => CurrentText is not null;
}

/// <summary>Everything that the block above 內容 and 對話 says at one moment.</summary>
internal sealed record StageSnapshot(StageKind Kind, string StateText, string Text)
{
    public string? SubText { get; init; }

    public string? GoText { get; init; }

    public IReadOnlyList<StagePhase> Phases { get; init; } = [];

    public StageAlso? Also { get; init; }

    public StageResult? Result { get; init; }

    public IReadOnlyList<StageFigureViewModel> Figures { get; init; } = [];

    /// <summary>The agents in the order of the list: the running ones, then the others, the newest first.</summary>
    public IReadOnlyList<(string Id, StageRow Row)> Rows { get; init; } = [];

    public IReadOnlyList<StageAgent> Agents { get; init; } = [];

    public int Running { get; init; }

    public bool HasCommand { get; init; }

    public bool HasQuiet { get; init; }

    public AttentionRule Rule { get; init; }

    /// <summary>The chat of another workspace that works or waits here; null for none.</summary>
    public Guid? VisitorId { get; init; }

    /// <summary>When one of the times above changes; null when none does by itself.</summary>
    public TimeSpan? NextChange { get; init; }
}

/// <summary>Reads the state of one workspace into the words of the accepted mockup (accepted-mockup decision).</summary>
/// <param name="hasPhases">False for a chat that gets no workspace.</param>
/// <param name="seen">The results that the developer looked at.</param>
/// <param name="shownAgent">The agent whose conversation is open; null for the lead's.</param>
/// <param name="hold">What the bubbles showed before; without it the newest action shows at once.</param>
/// <param name="isBuilding">True for a new task whose workspace is not there yet (building-scene decision).</param>
internal sealed class StageBuilder(
    Localizer localizer, TimeProvider time, HubState state, WorkspaceInfo workspace, bool hasPhases, TimeSpan quietAfter, IReadOnlySet<string> seen,
    string? shownAgent = null, ActionHold? hold = null, bool isBuilding = false)
{
    // As much of a task as a screen reader says: a terminal's lead has the whole first line of its prompt.
    private const int SpokenTask = 80;

    // How many seconds a text stands once it is typed, and at most since it was said (text-stands-first decision).
    private const double TextRest = 2;
    private const double TextMost = 6;

    private static readonly string[] Doers = ["verifier", "Explore"];

    private readonly DateTimeOffset _now = time.GetUtcNow();
    private readonly WorkspaceDetail? _detail = state.Details.GetValueOrDefault(workspace.Id);

    // Whose bubble shows an action, or will when the text in it stood long enough.
    private readonly HashSet<string> _acting = new(StringComparer.Ordinal);
    private TimeSpan? _next;

    public StageSnapshot Build()
    {
        var stage = AgentStage.Of(state, workspace, _now, quietAfter);
        var attention = WorkspaceAttention.Of(state, workspace, _detail);
        List<StageAgent> running = [.. stage.Agents.Where(a => a.IsRunning)];
        List<StageAgent> onStage = [.. stage.Agents.Where(IsOnStage)];
        if (running.Count == 0 && stage.Lead is { } waited && GoesOn(attention))
        {
            // What it did in the turn that is over is not what it does now.
            stage = stage with { Lead = waited with { State = StageAgentState.Working, Action = null } };
            attention = attention with { Rule = AttentionRule.Working };
        }

        foreach (var agent in running.Append(stage.Lead).OfType<StageAgent>().Where(a => a.State == StageAgentState.Working && a.Kind != StageAgentKind.Command))
        {
            Await(agent.LastActionAt + quietAfter);
        }

        var said = Sentence(stage, attention, running);
        var phases = Phases(attention);
        var snapshot = said with
        {
            Rule = attention.Rule,
            VisitorId = attention.Status.VisitorId,
            Phases = phases,
            Also = said.Kind == StageKind.Need ? Behind([.. running.Where(a => a.State != StageAgentState.NeedsYou)]) : null,
            Result = said.Kind == StageKind.Closed ? null : Result(stage),
            Figures = Figures(stage, attention, onStage.Count > 0 || stage.Lead is not null ? onStage : [.. stage.Agents.Where(IsIdleLead)], said),
            Rows = [.. onStage.Concat(stage.Agents.Where(a => !IsOnStage(a)).Reverse().OrderByDescending(a => a.EndedAt ?? a.LastActionAt ?? DateTimeOffset.MinValue))
                .Select(a => (a.Id, Row(a)))],
            Agents = stage.Agents,
            Running = running.Count,
            HasCommand = stage.Agents.Exists(a => a.Kind == StageAgentKind.Command),
            HasQuiet = running.Append(stage.Lead).Any(a => a?.State == StageAgentState.Quiet),
        };
        var current = stage.Agents.Exists(a => a.Id == shownAgent) ? shownAgent : AgentStage.LeadId;
        return snapshot with
        {
            Figures = [.. snapshot.Figures.Select(f => f.Id == current ? f with { CurrentText = T("stage.current") } : f)],
            Rows = [.. snapshot.Rows.Select(r => r.Id == current ? (r.Id, r.Row with { CurrentText = T("stage.current") }) : r)],
            NextChange = _next,
        };
    }

    private static bool IsOnStage(StageAgent agent) => agent.IsRunning || agent.WaitsForAgents;

    // A terminal's lead, which stands on the stage when nobody else is left (stage-without-app-lead decision).
    private static bool IsIdleLead(StageAgent agent) => agent is { Kind: StageAgentKind.Terminal, State: StageAgentState.Idle };

    // The lead ended its turn to wait for its agents, and the last of them is done: claude wakes it in a moment. When it does
    // not, it has stopped after all.
    private bool GoesOn(WorkspaceAttention attention)
    {
        if (attention.Rule != AttentionRule.Paused || AgentStage.WakesUntil(state, workspace.Id, attention.Pause) is not { } wakes || wakes <= _now)
        {
            return false;
        }

        Await(wakes);
        return true;
    }

    // ---------- the sentence ----------

    private StageSnapshot Sentence(AgentStage stage, WorkspaceAttention attention, List<StageAgent> running) => attention.Rule switch
    {
        AttentionRule.Prompt => Asked(stage, attention.Prompt!.Ask),
        AttentionRule.Failed => new(StageKind.Crashed, T("stage.state.crash"), isBuilding ? F("stage.building.crash", ExitText()) : ExitText()) { GoText = T("stage.go.why") },
        AttentionRule.MockupStop => Need(F("stage.need.mockup", attention.MockupStop!.Version ?? 0), "stage.go.review"),
        AttentionRule.SpecStop => Need(
            attention.SpecStop!.Kind == ReviewStopKind.SpecFinal ? T("stage.need.specFinal") : F("stage.need.specMid", attention.LowConfidence), "stage.go.review"),
        AttentionRule.VisitorWait => Need(T("wsSummary.now.visitorWaiting"), "stage.go.handle"),
        AttentionRule.TerminalWait => Need(T("wsSummary.now.terminalWaiting"), null),
        AttentionRule.Open => Need(F("stage.need.open", attention.UnlockedOpen), "stage.go.answer"),
        AttentionRule.ManualCases => Need(F("stage.need.manual", attention.ManualCases), _detail?.RunCommand is null ? "stage.go.check" : "stage.go.startChecks"),
        AttentionRule.ChecksUndelivered => Need(T("wsSummary.now.undelivered"), "stage.go.check"),
        AttentionRule.PrOpen => Need(WorkRowTexts.PrOpen(localizer, attention.PullRequest!), null),
        AttentionRule.Merged => new(
            StageKind.Closed,
            T("stage.state.closed"),
            F("wsBanner.merged", _detail?.Req?.Frontmatter.GetValueOrDefault("base") ?? T("inbox.close.baseUnknown"))),
        AttentionRule.Paused when attention.Pause is { Limit: { } limit } => Limited(limit),
        AttentionRule.Paused => new(StageKind.Stopped, T("stage.state.stop"), Reason(attention.Pause?.Text) is { } reason ? F("stage.quote", reason) : T("stage.stop.silent")),
        AttentionRule.Working => Working(stage, attention, running),
        _ => running.Count > 0 ? Working(stage, attention, running) : new(StageKind.Idle, T("workspaces.state.idle"), T(isBuilding ? "stage.building.idle" : "stage.idle")),
    };

    private StageSnapshot Need(string text, string? goKey) => new(StageKind.Need, T("stage.state.need"), text) { GoText = goKey is null ? null : T(goKey) };

    private StageSnapshot Asked(AgentStage stage, PermissionAsked ask)
    {
        var who = stage.Agents.Find(a => a is { State: StageAgentState.NeedsYou, ListedSessionId: null })?.Name ?? "lead";
        return ask.Questions is { } questions ? Need(F("stage.need.question", questions.Count, who), "stage.go.answer")
            : ConversationText.IsShell(ask.ToolName) ? Need(F("stage.need.command", who), "stage.go.handle")
            : Need(F("stage.need.tool", who, ask.ToolName), "stage.go.handle");
    }

    private StageSnapshot Limited(UsageLimitReached limit)
    {
        if (limit.ResetsAt is not { } at)
        {
            return new(StageKind.Limit, T("stage.state.limit"), T("stage.limit.unknown"));
        }

        Await(at);
        return at > _now
            ? new(StageKind.Limit, T("stage.state.limit"), F("stage.limit.at", AgentPauseTexts.At(localizer, time, at)))
            : Need(T("stage.limit.over"), "stage.go.continue");
    }

    private StageSnapshot Working(AgentStage stage, WorkspaceAttention attention, List<StageAgent> running)
    {
        var run = new StageSnapshot(StageKind.Running, T("stage.state.run"), string.Empty);
        if (isBuilding)
        {
            return run with
            {
                Text = T("stage.building"),
                SubText = stage.Lead is { State: StageAgentState.Quiet } still ? QuietText(still)
                    : stage.Lead is { StartedAt: { } from } && Age(from).TotalMinutes >= 1 ? Since(stage.Lead)
                    : null,
            };
        }

        var leadWorks = stage.Lead is { State: StageAgentState.Working or StageAgentState.Quiet };
        if (running.Count == 0 || (leadWorks && running.TrueForAll(a => a.Kind == StageAgentKind.Command)))
        {
            return running.Count == 0 && attention.Status.IsTerminal
                ? run with { Text = T("wsSummary.now.running") }
                : run with { Text = T("stage.lead.goesOn"), SubText = stage.Lead is { State: StageAgentState.Quiet } lead ? QuietText(lead) : null };
        }

        if (running.Count > 1)
        {
            var quiet = running.Count(a => a.State == StageAgentState.Quiet);
            return run with { Text = Count(running), SubText = quiet > 0 ? F("stage.quietCount", quiet) : null };
        }

        return run with { Text = Doing(running[0]), SubText = ForHowLong(running[0]) };
    }

    // "2 個 agent、1 個背景指令正在執行"
    private string Count(IReadOnlyList<StageAgent> agents)
    {
        var commands = agents.Count(a => a.Kind == StageAgentKind.Command);
        var others = agents.Count - commands;
        return commands == 0 ? F("stage.count.agents", others)
            : others == 0 ? F("stage.count.commands", commands)
            : F("stage.count.both", F("stage.count.agent", others), F("stage.count.command", commands));
    }

    private string Doing(StageAgent agent)
    {
        if (agent.Kind == StageAgentKind.Command)
        {
            return F("stage.command.runs", agent.Task);
        }

        if (agent.State == StageAgentState.WaitsForCommand)
        {
            return F("stage.waits", agent.Name);
        }

        var name = agent.Kind == StageAgentKind.Terminal ? F("stage.inTerminal", agent.Name) : agent.Name;
        if (agent.Task.Length == 0)
        {
            return F("stage.works", name);
        }

        // The task of some reads as what they do; the others get a verb, set off from a Latin word.
        return Doers.Contains(agent.Name, StringComparer.Ordinal) || T("stage.verbs").Split(',').Any(v => agent.Task.StartsWith(v, StringComparison.Ordinal))
            ? F("stage.does", name, agent.Task)
            : F("stage.worksOn", name, char.IsAsciiLetter(agent.Task[0]) ? " " + agent.Task : agent.Task);
    }

    private string? ForHowLong(StageAgent agent) =>
        agent.State == StageAgentState.Quiet ? QuietText(agent) : Since(agent);

    private string? Since(StageAgent agent) =>
        agent.StartedAt is { } at ? F("stage.since", Duration(Age(at))) : null;

    private string QuietText(StageAgent agent) => F("stage.quiet", Minutes(agent.LastActionAt));

    private StageAlso? Behind(List<StageAgent> agents) => agents switch
    {
        [] => null,
        [var one] => new(Doing(one), Since(one), one.Id, ShowText(one)),
        _ => new(Count(agents), null, null, null),
    };

    // A dead start has no code of its own.
    private string ExitText() =>
        WorkspaceSessions.Find(state, workspace.Id)?.ExitCode is { } code and >= 0 ? F("stage.exitCode", code) : T("stage.exit");

    // Why it stopped is what it said first; what comes after it may be about something else.
    private static string? Reason(string? text) =>
        text is null ? null : MarkdownTables.Flatten(text).Split("\n\n").Select(p => string.Join(' ', p.Split('\n').Select(LastLine.PlainText)).Trim()).FirstOrDefault(p => p.Length > 0);

    // ---------- the phases ----------

    private IReadOnlyList<StagePhase> Phases(WorkspaceAttention attention)
    {
        if (!hasPhases)
        {
            return [];
        }

        var isMerged = attention.Rule == AttentionRule.Merged;
        var isYourTurn = attention.ManualCases > 0;
        var checks = isYourTurn ? attention.ManualCases
            : isMerged ? 0
            : WorkspaceAttention.ManualCasesToCheck(WorkspaceAttention.HasVerificationStarted(workspace.Phase) ? workspace.Phase : "verify", _detail).Count;
        List<StagePhase> phases = [];
        foreach (var (key, segment) in WorkspacesViewModel.Phases.Zip(WorkspacesViewModel.Segments(workspace.Phase)))
        {
            var isVerify = key == "verify";
            var name = WorkspacesViewModel.PhaseName(localizer, key);
            var isDone = isMerged || segment == PhaseSegment.Done || (isVerify && isYourTurn);
            phases.Add(new(isDone ? F("stage.phase.done", name) : name, segment == PhaseSegment.Current && !isDone));
            if (isVerify && checks > 0)
            {
                phases.Add(new(F(isYourTurn ? "stage.check.now" : "stage.check.later", checks), isYourTurn, IsYourTurn: true));
            }
        }

        return phases;
    }

    // ---------- the last result ----------

    private StageResult? Result(AgentStage stage)
    {
        var last = stage.Agents.Select((agent, at) => (agent, at))
            .Where(a => a.agent is { EndedAt: not null, Kind: StageAgentKind.Subagent } && (a.agent.State == StageAgentState.Failed || (a.agent is { State: StageAgentState.Done, Name: "verifier" })))
            .OrderBy(a => a.agent.EndedAt).ThenBy(a => a.at).LastOrDefault();
        if (last.agent is not { } agent || seen.Contains(agent.Id))
        {
            return null;
        }

        if (agent.State == StageAgentState.Failed)
        {
            // A Latin word is set off from what follows.
            var task = agent.Task.Length > 0 && char.IsAscii(agent.Task[^1]) ? agent.Task + " " : agent.Task;
            return new(agent.Id, false, F("stage.result.failed", agent.Name, task).TrimEnd(), Said(agent));
        }

        // What sforge says about HEAD, read after the verifier ended (result-line decision).
        List<Core.Cli.CaseVerification> cases = _detail is { Verify: { } verify } && _detail.ReadAt >= agent.EndedAt ? [.. verify.Cases.Where(c => c.Level == "agent")] : [];
        if (cases.Count == 0 || cases.Exists(c => c is not { AtHead: true, Latest: not null }))
        {
            return null;
        }

        List<string> failed = [.. cases.Where(c => c.Latest!.Result is not ("PASS" or "PASS+NOTES")).Select(c => c.Id)];
        return failed.Count > 0 ? new(agent.Id, false, F("stage.result.some", cases.Count, cases.Count - failed.Count), F("stage.result.which", string.Join(T("stage.comma"), failed)))
            : stage.Agents.Skip(last.at + 1).Any(a => a.StartedAt >= agent.EndedAt) ? null
            : new(agent.Id, true, F("stage.result.all", cases.Count), null);
    }

    // ---------- the figures ----------

    private List<StageFigureViewModel> Figures(AgentStage stage, WorkspaceAttention attention, List<StageAgent> onStage, StageSnapshot said)
    {
        List<StageFigureViewModel> figures = [];
        if (stage.Lead is { } lead)
        {
            var (look, chip, sub) = Lead(lead, attention, onStage, said);
            var speech = said.Kind is StageKind.Crashed or StageKind.Closed or StageKind.Limit ? (null, false)
                : attention.Prompt?.Ask.Questions is [var first, ..] all && lead.State == StageAgentState.NeedsYou ? (F("stage.asks", all.Count, LastLine.PlainText(first.Question)), false)
                : Speech(lead);
            figures.Add(Figure(lead.Id, lead.Name, null, null, look, chip, sub, speech, T("stage.act.lead")) with { Said = Said(lead), IsBuilding = isBuilding });
        }

        figures.AddRange(onStage.Select(a =>
        {
            var (look, chip) = a switch
            {
                { WaitsForAgents: true } or { State: StageAgentState.Idle } => (FigureLook.Idle, null),
                { State: StageAgentState.NeedsYou } => (FigureLook.Need, T(a.ListedSessionId is null ? "stage.chip.allow" : "stage.chip.reply")),
                { Kind: StageAgentKind.Command } => (FigureLook.Command, null),
                { State: StageAgentState.Quiet } => (FigureLook.Stale, F("stage.chip.quiet", Minutes(a.LastActionAt))),
                { State: StageAgentState.WaitsForCommand } => (FigureLook.Wait, F("stage.chip.wait", Minutes(a.WaitsSince))),
                _ => (FigureLook.Work, null),
            };
            return Figure(a.Id, NameOf(a), SourceOf(a), a.Task, look, chip, a.WaitsForAgents ? T("stage.sub.waits") : IsIdleLead(a) ? T("workspaces.state.idle") : a.Task, Speech(a), look == FigureLook.Stale ? T("stage.act.quiet") : ShowText(a)) with { Said = Said(a) };
        }));
        hold?.Keep(_acting);
        return figures;
    }

    private (FigureLook Look, string? Chip, string? Sub) Lead(StageAgent lead, WorkspaceAttention attention, List<StageAgent> onStage, StageSnapshot said) => said.Kind switch
    {
        StageKind.Stopped => (FigureLook.Stopped, T("stage.chip.stopped"), null),
        StageKind.Limit => (FigureLook.Sit | FigureLook.Sleep | FigureLook.Shut, F("stage.chip.limit", said.Text), null),
        StageKind.Crashed => (FigureLook.Gone, T("stage.chip.gone"), null),
        StageKind.Closed => (FigureLook.Sit | FigureLook.Tea | FigureLook.Shut, T("stage.chip.closed"), null),
        StageKind.Need when NeedChip(lead, attention) is { } key => (FigureLook.Need, T(key), null),
        _ => lead.State switch
        {
            StageAgentState.Working when isBuilding => (FigureLook.Work, null, T("stage.building.sub")),

            // The house stands where the terminal would be.
            StageAgentState.WaitsForCommand when isBuilding => (FigureLook.Idle, F("stage.chip.wait", Minutes(lead.WaitsSince)), null),
            StageAgentState.Working when lead.WaitsForAgents => (FigureLook.Idle, null, T("stage.sub.waits")),
            StageAgentState.Working => (FigureLook.Work, null, T("stage.sub.working")),
            StageAgentState.WaitsForCommand => (FigureLook.Wait, F("stage.chip.wait", Minutes(lead.WaitsSince)), null),
            StageAgentState.Quiet => (FigureLook.Stale, F("stage.chip.quiet", Minutes(lead.LastActionAt)), null),
            _ => (FigureLook.Idle, null, T(onStage.Count > 0 ? "stage.sub.waits" : "workspaces.state.idle")),
        },
    };

    // Null when it is not the lead that asks, or when it works on meanwhile.
    private static string? NeedChip(StageAgent lead, WorkspaceAttention attention) => attention.Rule switch
    {
        AttentionRule.Prompt => lead.State != StageAgentState.NeedsYou ? null : attention.Prompt!.Ask.Questions is null ? "stage.chip.allow" : "stage.chip.answer",
        AttentionRule.VisitorWait or AttentionRule.TerminalWait => null,
        _ when lead.State is StageAgentState.Working or StageAgentState.Quiet => null,
        AttentionRule.MockupStop or AttentionRule.SpecStop => "stage.chip.review",
        AttentionRule.Open => "stage.chip.answer",
        AttentionRule.ManualCases or AttentionRule.ChecksUndelivered => "stage.chip.check",
        AttentionRule.PrOpen => "stage.chip.merge",
        _ => "stage.chip.continue",
    };

    private StageFigureViewModel Figure(string id, string name, string? source, string? task, FigureLook look, string? chip, string? sub, (string? Text, bool IsAction) speech, string action)
    {
        // A chip begins with its mark, which says nothing aloud.
        var status = chip is not null ? chip[(chip.IndexOf(' ', StringComparison.Ordinal) + 1)..]
            : isBuilding && id == AgentStage.LeadId && look == FigureLook.Work ? T("stage.building.spoken")
            : look is FigureLook.Work or FigureLook.Command ? T("stage.spoken.running")
            : sub;
        return new(id, name, look, Spoken(name, source, task is null ? null : Shortened(task), status, look == FigureLook.Stale ? null : speech.IsAction ? speech.Text : LastSaid(speech.Text), action))
        {
            Source = source,
            Chip = chip,
            Sub = sub,
            Speech = speech.Text,
            IsAction = speech.IsAction,
        };
    }

    private static string Shortened(string task) => task.Length > SpokenTask ? task[..(SpokenTask - 1)] + "…" : task;

    private string Spoken(string name, string? source, string? task, string? status, string? speech, string action) =>
        string.Join(T("stage.spoken.comma"), new[] { name, source, task, status, speech, action }.Where(p => !string.IsNullOrEmpty(p)));

    private string? LastSaid(string? said) => said is null ? null : F("stage.spoken.said", said.TrimEnd('。', '.'));

    // ---------- the list ----------

    private StageRow Row(StageAgent agent)
    {
        var said = Said(agent);
        var stateText = agent.State switch
        {
            StageAgentState.NeedsYou => T(agent.ListedSessionId is null ? "stage.row.allow" : "stage.row.reply"),
            StageAgentState.Failed => T("stage.row.failed"),
            StageAgentState.Stopped => T("stage.row.stopped"),
            StageAgentState.StoppedByDeveloper => T("stage.row.stoppedByYou"),
            StageAgentState.Done when said is null => T("stage.row.done"),
            _ => agent.WaitsForAgents ? T("stage.sub.waits") : null,
        };
        var label = agent.State switch
        {
            StageAgentState.WaitsForCommand => F("stage.chip.wait", Minutes(agent.WaitsSince)),
            StageAgentState.Quiet => F("stage.chip.quiet", Minutes(agent.LastActionAt)),
            _ => null,
        };
        var timeText = agent.State == StageAgentState.Idle ? T("workspaces.state.idle")
            : agent.StartedAt is not { } from ? string.Empty
            : agent.IsRunning ? Duration(Age(from))
            : agent.EndedAt is { } to ? Duration(to - from)
            : string.Empty;
        var status = stateText ?? label?[(label.IndexOf(' ', StringComparison.Ordinal) + 1)..]
            ?? T(agent.State == StageAgentState.Idle ? "workspaces.state.idle" : agent.IsRunning ? "stage.spoken.running" : "stage.row.done");
        var action = agent.State == StageAgentState.Quiet ? T("stage.act.quiet") : ShowText(agent);
        string SpokenWith(string task) => Spoken(NameOf(agent), SourceOf(agent), task, status, LastSaid(said), action);
        return new(NameOf(agent), agent.Task, SpokenWith(Shortened(agent.Task)))
        {
            ToolTipText = SpokenWith(agent.Task),
            IsRunning = IsOnStage(agent),
            NeedsYou = agent.State == StageAgentState.NeedsYou,
            IsFailed = agent.State == StageAgentState.Failed,
            Source = SourceOf(agent),
            StateText = stateText,
            Label = label,
            IsQuiet = agent.State == StageAgentState.Quiet,
            EndText = IsOnStage(agent) || agent.State == StageAgentState.Idle || said is null ? null : F("stage.quote", said),
            TimeText = timeText,
        };
    }

    // ---------- words ----------

    private string NameOf(StageAgent agent) => agent.Kind == StageAgentKind.Command ? T("stage.command") : agent.Name;

    private string? SourceOf(StageAgent agent) => agent.Kind switch
    {
        StageAgentKind.Role => T("stage.source.room"),
        StageAgentKind.Terminal => T("stage.source.terminal"),
        _ => null,
    };

    private string ShowText(StageAgent agent) => T(agent.Kind == StageAgentKind.Command ? "stage.act.output" : "stage.act.chat");

    // What it does now, once that is newer than what it said and that could be read (bubble-shows-action,
    // action-only-at-work, text-stands-first decisions).
    private (string? Text, bool IsAction) Speech(StageAgent agent) => agent switch
    {
        { State: StageAgentState.Quiet } => (QuietText(agent), false),
        { State: StageAgentState.Working, WaitsForAgents: false, Kind: not StageAgentKind.Command, Action: { } action } => Acting(agent, ActionText(action)),
        _ => (Said(agent), false),
    };

    private (string? Text, bool IsAction) Acting(StageAgent agent, string newest)
    {
        _acting.Add(agent.Id);
        if (Said(agent) is { } said && TextLeft(agent, said) is { } textLeft && textLeft > TimeSpan.Zero)
        {
            hold?.Expect(agent.Id, newest, textLeft);
            Await(_now + textLeft);
            return (said, false);
        }

        if (hold is null)
        {
            return (newest, true);
        }

        var (text, left) = hold.Show(agent.Id, newest);
        Await(_now + left);
        return (text, true);
    }

    private TimeSpan? TextLeft(StageAgent agent, string said) =>
        agent.LastTextAt + TimeSpan.FromSeconds(Math.Min((said.Length * StageFigureViewModel.LetterTime) + TextRest, TextMost)) - _now;

    // One line; of a file only its name (action-words decision).
    private string ActionText(ToolCallEntry action)
    {
        var argument = action.Argument?.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        var (key, text) = action.Name switch
        {
            "Edit" or "Write" or "NotebookEdit" => ("stage.action.edit", FileName(argument)),
            "Read" => ("stage.action.read", FileName(argument)),
            "Bash" or "PowerShell" => ("stage.action.run", argument),
            "Grep" or "Glob" => ("stage.action.search", argument),
            "WebFetch" => ("stage.action.fetch", argument),
            "Agent" or "Task" => ("stage.action.agent", argument),
            _ => (string.Empty, null),
        };
        return string.IsNullOrEmpty(text) ? F("stage.action.use", action.Name) : F(key, text);
    }

    private static string? FileName(string? path) => path?[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    // The result of an ended agent is what its last text begins with: what comes after it may be a note. Of the others the end
    // of what they said.
    private static string? Said(StageAgent agent) => agent is { EndedAt: not null, LastText: { } result } ? LastLine.FirstOf(result)
        : agent.LastText is not { } text ? null : MarkdownTables.Flatten(text).Split('\n').Reverse().Select(LastLine.PlainText).FirstOrDefault(l => l.Any(char.IsLetterOrDigit));

    private TimeSpan Age(DateTimeOffset at)
    {
        var age = _now > at ? _now - at : TimeSpan.Zero;
        Await(_now + TimeSpan.FromSeconds(60) - TimeSpan.FromTicks(age.Ticks % TimeSpan.TicksPerMinute));
        return age;
    }

    private int Minutes(DateTimeOffset? at) => at is { } from ? (int)Age(from).TotalMinutes : 0;

    private string Duration(TimeSpan age) => age.TotalMinutes < 60 ? F("stage.minutes", (int)age.TotalMinutes) : F("stage.hours", (int)age.TotalHours, age.Minutes);

    private void Await(DateTimeOffset? at)
    {
        if (at - _now is { } left && left > TimeSpan.Zero && !(left > _next))
        {
            _next = left;
        }
    }

    private string T(string key) => localizer.Get(key);

    private string F(string key, params object[] args) => localizer.Format(key, args);
}
