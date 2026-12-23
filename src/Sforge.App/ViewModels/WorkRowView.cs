using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>A row of a list that the pages derive again on every change; <see cref="AutomationId"/> tells it apart across them.</summary>
public interface IListRow
{
    string AutomationId { get; }

    /// <summary>What a screen reader says of the row.</summary>
    string AccessibleName { get; }
}

/// <summary>
/// What a row of work shows on every page that lists it: why it waits, its buttons, and what the developer began on them.
/// <see cref="WorkRowActions"/> fills it.
/// </summary>
public abstract record WorkRowView
{
    public abstract string Title { get; init; }

    /// <summary>waiting, failed, close, paused, running, or idle: the color of the row, its mark and its dot.</summary>
    public string StateKey { get; init; } = "idle";

    public string StateText { get; init; } = string.Empty;

    /// <summary>True when the row waits for the developer: it is tinted and says why.</summary>
    public bool IsWaiting { get; init; }

    /// <summary>The most urgent matter, or that the agent stopped; null when neither is.</summary>
    public string? ReasonText { get; init; }

    /// <summary>"另有 …", and answers that the agent did not take; null without either.</summary>
    public string? OtherText { get; init; }

    /// <summary>The last line of what the agent said when it stopped, or its usage limit; null otherwise (paused-in-lists decision).</summary>
    public string? LastText { get; init; }

    public bool CanClose { get; init; }

    public bool CanRestart { get; init; }

    public bool CanDismiss { get; init; }

    /// <summary>The session that failed, for <see cref="CanRestart"/> and <see cref="CanDismiss"/>; null without a failure.</summary>
    public Guid? FailedSessionId { get; init; }

    /// <summary>The session that stopped, for <see cref="CanDismiss"/>; null unless the row says so.</summary>
    public Guid? PausedSessionId { get; init; }

    public bool IsRestarting { get; init; }

    /// <summary>True between 收尾 and its answer: the row asks for the confirmation.</summary>
    public bool IsConfirmingClose { get; init; }

    /// <summary>True while the close runs: the strip stays and its buttons are off.</summary>
    public bool IsClosing { get; init; }

    /// <summary>確定收尾, or 收尾中… while the close runs.</summary>
    public string CloseConfirmLabel { get; init; } = string.Empty;

    /// <summary>無法收尾：…; null otherwise.</summary>
    public string? CloseError { get; init; }

    /// <summary>無法重新啟動 agent：…; null otherwise.</summary>
    public string? RestartError { get; init; }

    /// <summary>"開啟 PR #n ↗" or "開啟 MR !n ↗" while a PR / MR card waits; null otherwise.</summary>
    public string? OpenPrText { get; init; }

    public IRelayCommand? OpenPrCommand { get; init; }

    /// <summary>True when a button shows beside the text; the confirmation has its own line.</summary>
    public bool HasActions => (CanClose && !IsConfirmingClose) || CanRestart || CanDismiss || OpenPrText is not null;

    public bool CanRestartNow => !IsRestarting;

    public bool CanAnswerClose => !IsClosing;

    /// <summary>The title, the reason and the last line, which the row may cut.</summary>
    public string ToolTipText => string.Join(Environment.NewLine, new[] { Title, ReasonText, LastText }.OfType<string>());

    public virtual string ReasonAutomationId => $"{Page}Reason-{Suffix}";

    public virtual string OtherAutomationId => $"{Page}Other-{Suffix}";

    public string LastTextAutomationId => $"{Page}LastText-{Suffix}";

    public string TimeAutomationId => $"{Page}Time-{Suffix}";

    public string CloseAutomationId => $"{Page}Close-{Suffix}";

    public string CloseConfirmAutomationId => $"{Page}CloseConfirm-{Suffix}";

    public string CloseCancelAutomationId => $"{Page}CloseCancel-{Suffix}";

    public string CloseErrorAutomationId => $"{Page}CloseError-{Suffix}";

    public string RestartAutomationId => $"{Page}Restart-{Suffix}";

    public string RestartErrorAutomationId => $"{Page}RestartError-{Suffix}";

    public string DismissAutomationId => $"{Page}Dismiss-{Suffix}";

    public string OpenPrAutomationId => $"{Page}OpenPr-{Suffix}";

    /// <summary>What a screen reader says of the button: also whose PR / MR it opens.</summary>
    public string OpenPrAccessibleName => $"{OpenPrText}, {Title}";

    /// <summary>What the AutomationIds of the row's parts begin with: Overview or Workspace.</summary>
    protected abstract string Page { get; }

    /// <summary>What they end in.</summary>
    protected abstract string Suffix { get; }
}

/// <summary>
/// The buttons of the rows of one page: 收尾 with its question, 重新啟動 agent, 不用處理 and 開啟 PR (handle-place). The rows
/// are derived again on every change, so what the developer began on one is kept here by a key of the page.
/// </summary>
/// <param name="changed">Derives the rows of the page again.</param>
public sealed class WorkRowActions(
    ForgeHub hub,
    Localizer localizer,
    TimeProvider time,
    Action changed,
    IWorkspaceCloser? closer,
    IAgentSessions? sessions,
    ILinkOpener? links,
    INotificationService? notifications)
{
    private readonly Dictionary<string, RowState> _states = new(StringComparer.Ordinal);

    public string CloseLabel => localizer.Get("inbox.close.button");

    public string CloseConfirmText => localizer.Get("inbox.close.confirmText");

    public string CloseCancelLabel => localizer.Get("inbox.close.cancel");

    public string RestartLabel => localizer.Get("inbox.failed.restart");

    public string DismissLabel => localizer.Get("inbox.failed.dismiss");

    /// <summary>順序有更新 of the list (reorder-hold decision).</summary>
    public string NewOrderLabel => localizer.Get("overview.newOrder");

    /// <summary>The view with what the row says and offers; <paramref name="state"/> is that of the row's repository.</summary>
    internal T Describe<T>(T view, WorkRow row, HubState state)
        where T : WorkRowView
    {
        WorkRowView plain = view;
        var failed = (row.Item as FailedSessionItem)?.Session.SessionId;
        var paused = row.Pause is null ? null : row.SessionId ?? WorkspaceSessions.Find(state, row.WorkspaceId!)?.SessionId;
        var card = WorkRowTexts.PrCardOf(row);
        return (T)(plain with
        {
            StateKey = WorkRowTexts.StateKey(row),
            StateText = WorkRowTexts.State(localizer, row),
            IsWaiting = row.IsWaiting,
            ReasonText = WorkRowTexts.Reason(localizer, row),
            OtherText = WorkRowTexts.Others(localizer, row),
            LastText = row.Pause is { } pause ? AgentPauseTexts.InList(localizer, time, pause) : null,
            CanClose = row.Item is CloseItem,
            CloseConfirmLabel = localizer.Get("inbox.close.confirm"),
            CanRestart = failed is not null,
            CanDismiss = failed is not null || paused is not null,
            FailedSessionId = failed,
            PausedSessionId = paused,
            OpenPrText = QuestionItemViewModel.OpenPrTextOf(card, localizer),
            OpenPrCommand = card?.Url is { } url ? new RelayCommand(() => links?.Open(url)) : null,
        });
    }

    /// <summary>The view with what the developer began on it.</summary>
    internal T WithState<T>(string key, T view)
        where T : WorkRowView
    {
        if (!_states.TryGetValue(key, out var state))
        {
            return view;
        }

        WorkRowView plain = view;
        return (T)(plain with
        {
            IsConfirmingClose = view.CanClose && state.IsConfirmingClose,
            IsClosing = state.IsClosing,
            CloseConfirmLabel = localizer.Get(state.IsClosing ? "inbox.close.closing" : "inbox.close.confirm"),
            IsRestarting = state.IsRestarting,
            CloseError = view.CanClose ? state.CloseError : null,
            RestartError = view.CanRestart ? state.RestartError : null,
        });
    }

    /// <summary>A row that is gone, or whose button is, forgets what was begun on it.</summary>
    internal void KeepOnly<T>(IEnumerable<T> rows, Func<T, string> keyOf)
        where T : WorkRowView
    {
        foreach (var gone in _states.Keys.Except(rows.Where(r => r.CanClose || r.CanRestart).Select(keyOf)).ToList())
        {
            _states.Remove(gone);
        }
    }

    public void Clear() => _states.Clear();

    /// <summary>收尾: the row asks for the confirmation.</summary>
    public void AskToClose(string key) => Change(key, state => state.IsClosing ? state : new RowState { IsConfirmingClose = true });

    public void CancelClose(string key) => Change(key, state => state.IsClosing ? state : new RowState());

    /// <summary>確定收尾: closes the workspace in its own repository; the app stays where it is.</summary>
    public async Task CloseAsync(string key, string? repository, string workspaceId, string title)
    {
        if (closer is null || StateOf(key).IsClosing)
        {
            return;
        }

        Change(key, state => state with { IsConfirmingClose = true, IsClosing = true });
        string? error;
        try
        {
            error = await closer.CloseAsync(repository, workspaceId).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = ex.Message;
        }

        Change(key, _ => new RowState { CloseError = error is null ? null : localizer.Format("inbox.close.error", error) });
        if (error is null)
        {
            notifications?.Show(localizer.Format("inbox.close.done", title));
        }
    }

    /// <summary>重新啟動 agent: starts the row's failed agent again.</summary>
    public async Task RestartAsync(string key, Guid? failed)
    {
        if (sessions is null || failed is not { } session || StateOf(key).IsRestarting)
        {
            return;
        }

        Change(key, _ => new RowState { IsRestarting = true });
        string? error = null;
        try
        {
            await sessions.RestartAsync(session).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = ex.Message;
        }

        Change(key, _ => new RowState { RestartError = error is null ? null : localizer.Format("inbox.failed.restartError", error) });
    }

    /// <summary>不用處理: the row's failure, or its agent that stopped, needs nothing.</summary>
    public void Dismiss(WorkRowView row)
    {
        if (row.FailedSessionId is { } failed)
        {
            hub.Apply(new AgentFailureDismissed(failed, time.GetUtcNow()));
        }
        else if (row.PausedSessionId is { } paused)
        {
            hub.Apply(new AgentPauseDismissed(paused, time.GetUtcNow()));
        }
    }

    private RowState StateOf(string key) => _states.GetValueOrDefault(key) ?? new RowState();

    private void Change(string key, Func<RowState, RowState> change)
    {
        _states[key] = change(StateOf(key));
        changed();
    }

    private sealed record RowState
    {
        public bool IsConfirmingClose { get; init; }

        public bool IsClosing { get; init; }

        public bool IsRestarting { get; init; }

        public string? CloseError { get; init; }

        public string? RestartError { get; init; }
    }
}
