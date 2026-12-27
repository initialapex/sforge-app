using Sforge.App.Core.Cli;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;

namespace Sforge.App.Core.Hub;

/// <summary>The rules that say what a workspace's state is, in their order: the first that applies wins (waiting-scope decision).</summary>
public enum AttentionRule
{
    /// <summary>The app's agent waits for the answer of a permission prompt or a question.</summary>
    Prompt,

    /// <summary>The app's agent ended on its own.</summary>
    Failed,

    /// <summary>The lead waits for the review of a mockup version.</summary>
    MockupStop,

    /// <summary>The lead waits for the review of the spec or of its low-confidence items.</summary>
    SpecStop,

    /// <summary>The app's chat of another workspace waits here.</summary>
    VisitorWait,

    /// <summary>An agent waits in a terminal.</summary>
    TerminalWait,

    /// <summary>Open entries that can be answered now, also while an agent works (color-priority decision).</summary>
    Open,

    /// <summary>Manual cases that the developer has not judged at HEAD, once verification has started (manual-phases decision).</summary>
    ManualCases,

    /// <summary>Every manual case is judged, but the lead has not heard of it (undelivered-place decision).</summary>
    ChecksUndelivered,

    Working,

    /// <summary>The PR is merged.</summary>
    Merged,

    /// <summary>No agent is at work, and the PR or MR that the app's agent opened is not merged: the developer merges it (pr-wait-counts decision).</summary>
    PrOpen,

    /// <summary>The app's agent ended its turn and left nothing formal to answer: neutral, it does not count as waiting (paused-state decision).</summary>
    Paused,

    Idle,
}

/// <summary>
/// Which rule gives the state of a workspace, for the detail page's banner and the workspace list alike,
/// and what the rules counted. <see cref="Status"/> is what its agent does, whatever the rule is.
/// </summary>
public sealed record WorkspaceAttention(AttentionRule Rule, WorkspaceStatus Status)
{
    // The phases whose manual cases wait for the developer: verification has started.
    private static readonly HashSet<string> VerifyPhases = new(["verify", "integrate", "pr"], StringComparer.OrdinalIgnoreCase);

    /// <summary>The oldest prompt that the workspace's app session waits on.</summary>
    public PendingPermission? Prompt { get; init; }

    /// <summary>The review stops that wait, in file order: at most one of a mockup and one of the spec.</summary>
    public IReadOnlyList<ReviewStop> Stops { get; init; } = [];

    public ReviewStop? MockupStop => Stops.FirstOrDefault(s => s.Kind == ReviewStopKind.Mockup);

    public ReviewStop? SpecStop => Stops.FirstOrDefault(s => s.Kind != ReviewStopKind.Mockup);

    /// <summary>The items at <c>review: needed</c>, which a spec-mid stop asks about.</summary>
    public int LowConfidence { get; init; }

    /// <summary>The Open entries that can be answered now; 0 while the agent's own question already asks for them (detail-banner decision).</summary>
    public int UnlockedOpen { get; init; }

    /// <summary>
    /// How the app's agent stopped, while <see cref="Rule"/> is <see cref="AttentionRule.Paused"/> or
    /// <see cref="AttentionRule.PrOpen"/>, which keeps what the agent said (pr-wait-text decision); null otherwise.
    /// </summary>
    public AgentPause? Pause { get; init; }

    /// <summary>
    /// The last PR or MR card in the conversation of the workspace's app session, answered or not, whatever
    /// <see cref="Rule"/> is (pr-link-source decision); null when the app never saw one.
    /// </summary>
    public PrCard? PullRequest { get; init; }

    /// <summary>The sent answers of open questions while the turn that got them runs: they do not wait (sent-not-waiting decision).</summary>
    public int AnswersInFlight { get; init; }

    /// <summary>The open questions whose sent answer the agent did not take before its turn ended, in Open order (sent-not-waiting decision).</summary>
    public IReadOnlyList<string> NotTaken { get; init; } = [];

    /// <summary>The manual cases that wait for the developer now: none while an agent is at work (manual-after-agents decision).</summary>
    public int ManualCases { get; init; }

    /// <summary>Every verdict is recorded at HEAD and the lead has not heard of it (undelivered-place decision).</summary>
    public bool HasUndeliveredChecks { get; init; }

    /// <summary>The state that <see cref="Rule"/> stands for; a merged workspace is idle (merged-stays decision).</summary>
    public SessionActivity Activity => Rule switch
    {
        AttentionRule.Failed => SessionActivity.Failed,
        AttentionRule.Working => SessionActivity.Working,
        AttentionRule.Merged or AttentionRule.Paused or AttentionRule.Idle => SessionActivity.Idle,
        _ => SessionActivity.Waiting,
    };

    /// <param name="detail">What was last read of the workspace; null before the first read, and then only its agents count.</param>
    public static WorkspaceAttention Of(HubState state, WorkspaceInfo workspace, WorkspaceDetail? detail)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(workspace);
        var status = WorkspaceStatus.Of(state, workspace);
        var session = WorkspaceSessions.Find(state, workspace.Id);
        var req = detail?.Req;
        var sent = SentOpen(state, workspace.Id, req);
        var isWorking = IsAtWork(state, session);
        var isMerged = state.Merged.Contains(workspace.Id, StringComparer.Ordinal);
        var attention = new WorkspaceAttention(AttentionRule.Idle, status)
        {
            Prompt = session is null ? null : state.Permissions.FirstOrDefault(p => p.Ask.SessionId == session.SessionId),
            Stops = detail is null ? [] : ReviewStops.Waiting(detail.Stops, detail.StopAnswers),
            LowConfidence = LowConfidenceCount(req),
            UnlockedOpen = WorkspaceSessions.AsksInTurn(state, workspace.Id) ? 0 : ToAnswer(state, workspace.Id, req).Count,
            AnswersInFlight = isWorking ? sent.Count : 0,
            NotTaken = isWorking ? [] : sent,
            ManualCases = ManualCasesWaiting(state, workspace, detail).Count,
            PullRequest = PullRequestOf(state, session),
            HasUndeliveredChecks = detail is { Handoff.Head: { } told, Verify.Head: { } head } && told == head,
        };
        var pause = PauseOf(state, workspace, session, status);
        var rule = attention.FirstRule(MergeSource.IsPr(workspace), isMerged, pause is not null);
        return attention with { Rule = rule, Pause = rule is AttentionRule.Paused or AttentionRule.PrOpen ? pause : null };
    }

    /// <summary>The Open entries that no other one locks, in Open order.</summary>
    public static IReadOnlyList<OpenView> Unlocked(ReqView? req) =>
        req is null ? [] : [.. req.Open.Where(o => WaitsFor(o, req.Open) is null)];

    /// <summary>
    /// The Open entries that the developer can answer now (one-count decision): not locked, and not answered in a turn that
    /// still runs. The agent's own question may ask for them already (<see cref="WorkspaceSessions.AsksInTurn"/>).
    /// </summary>
    public static IReadOnlyList<OpenView> ToAnswer(HubState state, string workspaceId, ReqView? req)
    {
        ArgumentNullException.ThrowIfNull(state);
        var sent = IsAtWork(state, WorkspaceSessions.Find(state, workspaceId)) ? SentOpen(state, workspaceId, req) : [];
        return [.. Unlocked(req).Where(o => !sent.Contains(o.Name, StringComparer.Ordinal))];
    }

    /// <summary>
    /// The ids of the manual cases that wait for the developer now. While a lead or one of its agents works, what is to be
    /// checked may still change, so they come later; a background command alone does not hold them back, because it may be the
    /// program that the developer is to look at (manual-after-agents decision).
    /// </summary>
    public static IReadOnlyList<string> ManualCasesWaiting(HubState state, WorkspaceInfo workspace, WorkspaceDetail? detail)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(workspace);
        return IsAtWork(state, WorkspaceSessions.Find(state, workspace.Id))
            || WorkspaceStatus.Of(state, workspace) is { Activity: SessionActivity.Working, Commands.Count: 0 }
            || WorkspaceSessions.TerminalSubagentsOf(state, workspace).Count > 0
                ? []
                : ManualCasesToCheck(workspace.Phase, detail);
    }

    /// <summary>The ids of the manual cases that the developer has to judge, now or once the agents are done, by <see cref="IsManualCaseWaiting"/>.</summary>
    public static IReadOnlyList<string> ManualCasesToCheck(string phase, WorkspaceDetail? detail)
    {
        var acceptance = detail?.Req?.Acceptance ?? [];
        var verified = detail?.Verify?.Cases ?? [];
        return
        [
            .. acceptance.Where(c => IsManualCaseWaiting(phase, c, verified.FirstOrDefault(v => v.Id == c.Id))).Select(c => c.Id),
            .. verified.Where(v => IsManualCaseWaiting(phase, v.Level, v) && !acceptance.Any(c => c.Id == v.Id)).Select(v => v.Id),
        ];
    }

    // The questions still in Open that have an answer sent to the app's agent.
    private static IReadOnlyList<string> SentOpen(HubState state, string workspaceId, ReqView? req) =>
        req is not null && state.Drafts.GetValueOrDefault(workspaceId)?.Sent is { } sent
            ? [.. req.Open.Select(o => o.Name).Where(sent.Answers.ContainsKey)]
            : [];

    // Its turn runs, also while a prompt waits in it, or its background subagents do. Not its own background commands: an
    // answer it did not take must show again, also while a server that never ends runs (sent-answers decision).
    private static bool IsAtWork(HubState state, AgentSessionInfo? session) =>
        session is not null && state.Transcripts.GetValueOrDefault(session.SessionId) is { TurnRunning: true } or { Subagents.Count: > 0 };

    private static PrCard? PullRequestOf(HubState state, AgentSessionInfo? session)
    {
        if (session is null || state.Transcripts.GetValueOrDefault(session.SessionId) is not { Entries: var entries })
        {
            return null;
        }

        for (var at = entries.Count - 1; at >= 0; at--)
        {
            if (entries[at] is PermissionEntry { Ask.Questions: { } questions } && PrCard.Read(questions) is { Url: not null } card)
            {
                return card;
            }
        }

        return null;
    }

    // paused-when-done: what the app's agent said last is not how things are once a terminal's agent was active after it.
    // The end of claude is newer than both, so the stop itself is compared where the list names the sessions.
    private static AgentPause? PauseOf(HubState state, WorkspaceInfo workspace, AgentSessionInfo? session, WorkspaceStatus status) =>
        session is not null
        && state.Transcripts.GetValueOrDefault(session.SessionId)?.Pause is { } pause
        && !status.IsTerminal
        && !(workspace.Sessions is not null && WorkspaceSessions.TerminalAgentOf(state, workspace)?.At > pause.At)
            ? pause
            : null;

    /// <summary>
    /// The name of the other Open entry that this entry's <c>after:</c> waits for, which locks it (open-card-rule); null
    /// when it can be answered now.
    /// </summary>
    public static string? WaitsFor(OpenView entry, IReadOnlyList<OpenView> open)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.After?.Trim() is { Length: > 0 } after
            && open.Any(o => !ReferenceEquals(o, entry) && string.Equals(o.Name, after, StringComparison.Ordinal))
                ? after
                : null;
    }

    /// <summary>
    /// True for a manual case without a result at HEAD once verification has started, also when an agent only noted what it
    /// saw (observation-source decision); one that failed at HEAD waits for the agent.
    /// </summary>
    public static bool IsManualCaseWaiting(string phase, CaseView item, CaseVerification? verification)
    {
        ArgumentNullException.ThrowIfNull(item);
        return IsManualCaseWaiting(phase, item.Level ?? verification?.Level, verification);
    }

    private static bool IsManualCaseWaiting(string phase, string? level, CaseVerification? verification) =>
        HasVerificationStarted(phase) && IsManual(level) && (verification is not { Latest: { } latest, AtHead: true } || IsObservation(latest));

    /// <summary>True for what an agent saw of a manual case, which is no verdict (observation-source decision).</summary>
    public static bool IsObservation(LatestResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Result == "INCONCLUSIVE" && !IsDeveloper(result);
    }

    public static bool IsDeveloper(LatestResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return string.Equals(result.By, "developer", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True from phase verify on: manual cases wait for the developer then, who can judge them (manual-phases decision).</summary>
    public static bool HasVerificationStarted(string phase) => VerifyPhases.Contains(phase);

    public static bool IsManual(string? level) => string.Equals(level, "manual", StringComparison.OrdinalIgnoreCase);

    /// <summary>The Decisions and cases marked <c>review: needed</c> (decision-review-field).</summary>
    public static int LowConfidenceCount(ReqView? req) =>
        req is null ? 0 : req.Decisions.Count(IsLowConfidence) + req.Acceptance.Count(IsLowConfidence);

    public static bool IsLowConfidence(DecisionView decision) => IsNeeded(decision?.Fields?.GetValueOrDefault("review"));

    public static bool IsLowConfidence(CaseView item) => IsNeeded(item?.Review) || IsNeeded(item?.Fields?.GetValueOrDefault("review"));

    private static bool IsNeeded(string? review) => string.Equals(review?.Trim(), "needed", StringComparison.OrdinalIgnoreCase);

    // banner-order: the review stop the lead waits on comes after the app agent's prompts and failure, before a terminal
    // agent that waits; a mockup before the spec.
    private AttentionRule FirstRule(bool isInPr, bool isMerged, bool isPaused) =>
        Prompt is not null ? AttentionRule.Prompt
        : Status.Activity == SessionActivity.Failed ? AttentionRule.Failed
        : MockupStop is not null ? AttentionRule.MockupStop
        : SpecStop is not null ? AttentionRule.SpecStop
        // The app's own wait is the prompt above.
        : Status.Activity == SessionActivity.Waiting ? Status.VisitorId is not null ? AttentionRule.VisitorWait : AttentionRule.TerminalWait
        : UnlockedOpen > 0 ? AttentionRule.Open
        : ManualCases > 0 ? AttentionRule.ManualCases
        : HasUndeliveredChecks ? AttentionRule.ChecksUndelivered
        : Status.Activity == SessionActivity.Working ? AttentionRule.Working
        : isMerged ? AttentionRule.Merged
        // Only in phase pr does anybody look whether it is merged.
        : isInPr && PullRequest is not null ? AttentionRule.PrOpen
        : isPaused ? AttentionRule.Paused
        : AttentionRule.Idle;
}
