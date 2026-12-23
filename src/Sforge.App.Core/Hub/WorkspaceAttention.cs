using Sforge.App.Core.Cli;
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

    Idle,
}

/// <summary>
/// Which rule gives the state of a workspace, for the detail page's banner, the workspace list and the overview alike,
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

    /// <summary>The manual cases for which <see cref="IsManualCaseWaiting"/> is true.</summary>
    public int ManualCases { get; init; }

    /// <summary>Every verdict is recorded at HEAD and the lead has not heard of it (undelivered-place decision).</summary>
    public bool HasUndeliveredChecks { get; init; }

    /// <summary>The state that <see cref="Rule"/> stands for; a merged workspace is idle (merged-stays decision).</summary>
    public SessionActivity Activity => Rule switch
    {
        AttentionRule.Failed => SessionActivity.Failed,
        AttentionRule.Working => SessionActivity.Working,
        AttentionRule.Merged or AttentionRule.Idle => SessionActivity.Idle,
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
        var attention = new WorkspaceAttention(AttentionRule.Idle, status)
        {
            Prompt = session is null ? null : state.Permissions.FirstOrDefault(p => p.Ask.SessionId == session.SessionId),
            Stops = detail is null ? [] : ReviewStops.Waiting(detail.Stops, detail.StopAnswers),
            LowConfidence = LowConfidenceCount(req),
            UnlockedOpen = WorkspaceSessions.AsksInTurn(state, workspace.Id) ? 0 : req?.Open.Count(o => WaitsFor(o, req.Open) is null) ?? 0,
            ManualCases = ManualCasesToCheck(workspace.Phase, detail).Count,
            HasUndeliveredChecks = detail is { Handoff.Head: { } told, Verify.Head: { } head } && told == head,
        };
        return attention with { Rule = attention.FirstRule(state.Merged.Contains(workspace.Id, StringComparer.Ordinal)) };
    }

    /// <summary>The ids of the manual cases that wait for the developer, by <see cref="IsManualCaseWaiting"/>.</summary>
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
        IsVerifying(phase) && IsManual(level) && (verification is not { Latest: { } latest, AtHead: true } || IsObservation(latest));

    /// <summary>True once manual cases can be judged: phase verify, integrate or pr (manual-phases decision).</summary>
    public static bool IsVerifying(string phase) => VerifyPhases.Contains(phase);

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

    public static bool IsManual(string? level) => string.Equals(level, "manual", StringComparison.OrdinalIgnoreCase);

    /// <summary>The Decisions and cases marked <c>review: needed</c> (decision-review-field).</summary>
    public static int LowConfidenceCount(ReqView? req) =>
        req is null ? 0 : req.Decisions.Count(IsLowConfidence) + req.Acceptance.Count(IsLowConfidence);

    public static bool IsLowConfidence(DecisionView decision) => IsNeeded(decision?.Fields?.GetValueOrDefault("review"));

    public static bool IsLowConfidence(CaseView item) => IsNeeded(item?.Review) || IsNeeded(item?.Fields?.GetValueOrDefault("review"));

    private static bool IsNeeded(string? review) => string.Equals(review?.Trim(), "needed", StringComparison.OrdinalIgnoreCase);

    // banner-order: the review stop the lead waits on comes after the app agent's prompts and failure, before a terminal
    // agent that waits; a mockup before the spec.
    private AttentionRule FirstRule(bool isMerged) =>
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
        : AttentionRule.Idle;
}
