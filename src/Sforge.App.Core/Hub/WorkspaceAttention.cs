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

    /// <summary>Manual cases to check in phase verify.</summary>
    ManualCases,

    Working,

    /// <summary>The PR is merged.</summary>
    Merged,

    /// <summary>The app's agent ended its turn and left nothing formal to answer: neutral, it does not count as waiting (paused-state decision).</summary>
    Paused,

    Idle,
}

/// <summary>
/// Which rule gives the state of a workspace, for the detail page's banner, the workspace list and the overview alike,
/// and what the rules counted. <see cref="Status"/> is what its agent does, whatever the rule is.
/// </summary>
public sealed record WorkspaceAttention(AttentionRule Rule, WorkspaceStatus Status)
{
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

    /// <summary>How the app's agent stopped, while <see cref="Rule"/> is <see cref="AttentionRule.Paused"/>; null otherwise.</summary>
    public AgentPause? Pause { get; init; }

    /// <summary>The sent answers of open questions while the turn that got them runs: they do not wait (sent-not-waiting decision).</summary>
    public int AnswersInFlight { get; init; }

    /// <summary>The open questions whose sent answer the agent did not take before its turn ended, in Open order (sent-not-waiting decision).</summary>
    public IReadOnlyList<string> NotTaken { get; init; } = [];

    /// <summary>The manual cases for which <see cref="IsManualCaseWaiting"/> is true.</summary>
    public int ManualCases { get; init; }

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
            ManualCases = req?.Acceptance.Count(c => IsManualCaseWaiting(workspace.Phase, c, detail!.Verify?.Cases.FirstOrDefault(v => v.Id == c.Id))) ?? 0,
        };
        return attention with { Rule = attention.FirstRule(state.Merged.Contains(workspace.Id, StringComparer.Ordinal)) };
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
    /// True for a manual case without a result at HEAD in phase verify; one that failed at HEAD waits for the agent.
    /// </summary>
    public static bool IsManualCaseWaiting(string phase, CaseView item, CaseVerification? verification)
    {
        ArgumentNullException.ThrowIfNull(item);
        return phase == "verify" && IsManual(item.Level ?? verification?.Level) && verification is not { Latest: not null, AtHead: true };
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
        : Status.Activity == SessionActivity.Working ? AttentionRule.Working
        : isMerged ? AttentionRule.Merged
        : AttentionRule.Idle;
}
