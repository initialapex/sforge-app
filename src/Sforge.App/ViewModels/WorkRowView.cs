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

    /// <summary>The reason is an answer that did not reach the agent.</summary>
    public bool HasSendError { get; init; }

    /// <summary>The reason is what was sent from the row, which does not wait any more.</summary>
    public bool IsSent { get; init; }

    /// <summary>What the row shows of its expansion; null on a page whose rows only open.</summary>
    public RowInPlace? InPlace { get; init; }

    /// <summary>"另有 …", and answers that the agent did not take; null without either.</summary>
    public string? OtherText { get; init; }

    /// <summary>The last line of what the agent said when it stopped, or its usage limit; null otherwise (paused-in-lists decision).</summary>
    public string? LastText { get; init; }

    /// <summary>What the agent said last while it works; null while it does not, and of an agent in a terminal (last-line-rules decision).</summary>
    public LastLineViewModel? LastLine { get; init; }

    /// <summary>The merged workspace of the row, which 收尾 closes; null when there is nothing to close.</summary>
    public CloseItem? ToClose { get; init; }

    public bool CanClose => ToClose is not null;

    public bool CanRestart { get; init; }

    public bool CanDismiss { get; init; }

    /// <summary>The session that failed, for <see cref="CanRestart"/> and <see cref="CanDismiss"/>; null without a failure.</summary>
    public Guid? FailedSessionId { get; init; }

    /// <summary>The session that stopped, for <see cref="CanDismiss"/>; null unless the row says so.</summary>
    public Guid? PausedSessionId { get; init; }

    public bool IsRestarting { get; init; }

    /// <summary>True between 收尾 and its answer: the row asks for the confirmation.</summary>
    public bool IsConfirmingClose => CloseStrip is not null;

    /// <summary>The confirmation of 收尾; null when the row does not ask.</summary>
    public CloseStrip? CloseStrip { get; init; }

    /// <summary>無法收尾：…; null otherwise.</summary>
    public string? CloseError { get; init; }

    /// <summary>無法重新啟動 agent：…; null otherwise.</summary>
    public string? RestartError { get; init; }

    /// <summary>"開啟 PR #n ↗" or "開啟 MR !n ↗" while a PR / MR card, or the PR / MR itself, waits; null otherwise.</summary>
    public string? OpenPrText { get; init; }

    public IRelayCommand? OpenPrCommand { get; init; }

    /// <summary>The countdown of an answer picked in the row's workspace, with 復原; null when none runs (undo-on-leave).</summary>
    public CountdownViewModel? Countdown { get; init; }

    public string UndoAutomationId => $"{Page}Undo-{Suffix}";

    /// <summary>True when a button shows beside the text; the confirmation has its own line.</summary>
    public virtual bool HasActions => (CanClose && !IsConfirmingClose) || CanRestart || CanDismiss || OpenPrText is not null || Countdown is not null;

    public bool CanRestartNow => !IsRestarting;

    /// <summary>The title, the reason and the last line, which the row may cut.</summary>
    public string ToolTipText => string.Join(Environment.NewLine, new[] { Title, ReasonText, LastText }.OfType<string>());

    public string CardAutomationId => $"{PartPrefix}Card-{Suffix}";

    public string DraftAutomationId => $"{PartPrefix}Draft-{Suffix}";

    public string HandledAutomationId => $"{PartPrefix}Handled-{Suffix}";

    public string HandledNextAutomationId => $"{PartPrefix}HandledNext-{Suffix}";

    public virtual string ReasonAutomationId => $"{Page}Reason-{Suffix}";

    public virtual string OtherAutomationId => $"{Page}Other-{Suffix}";

    public string LastTextAutomationId => $"{Page}LastText-{Suffix}";

    public string LastLineAutomationId => $"{Page}LastLineButton-{Suffix}";

    public string TimeAutomationId => $"{Page}Time-{Suffix}";

    public string CloseAutomationId => $"{Page}Close-{Suffix}";

    public string CloseConfirmAutomationId => $"{Page}CloseConfirm-{Suffix}";

    public string CloseCancelAutomationId => $"{Page}CloseCancel-{Suffix}";

    public string CloseTextAutomationId => $"{Page}CloseText-{Suffix}";

    public string CloseFilesAutomationId => $"{Page}CloseFiles-{Suffix}";

    public string CloseDiscardAutomationId => $"{Page}CloseDiscard-{Suffix}";

    public string CloseOpenFolderAutomationId => $"{Page}CloseOpenFolder-{Suffix}";

    public string CloseRetryAutomationId => $"{Page}CloseRetry-{Suffix}";

    public string CloseErrorAutomationId => $"{Page}CloseError-{Suffix}";

    public string RestartAutomationId => $"{Page}Restart-{Suffix}";

    public string RestartErrorAutomationId => $"{Page}RestartError-{Suffix}";

    public string DismissAutomationId => $"{Page}Dismiss-{Suffix}";

    public string OpenPrAutomationId => $"{Page}OpenPr-{Suffix}";

    /// <summary>What a screen reader says of the button: also whose PR / MR it opens.</summary>
    public string OpenPrAccessibleName => $"{OpenPrText}, {Title}";

    /// <summary>What the AutomationIds of the row's parts begin with: Overview or Workspace.</summary>
    protected abstract string Page { get; }

    /// <summary>What the AutomationIds of the expansion begin with, which also name the kind of the row.</summary>
    protected virtual string PartPrefix => Page;

    /// <summary>Opens the page of the row, for a press on a row whose matter has just gone.</summary>
    internal virtual void PressOpens()
    {
    }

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
    INotificationService? notifications,
    IFolderOpener? folders,
    QuestionDesk? desk = null)
{
    private readonly Countdowns? _countdowns = desk is null ? null : new Countdowns(desk, hub, time, localizer);

    private readonly LastLines _lastLines = new(hub, localizer, time);

    private readonly Dictionary<string, RowState> _states = new(StringComparer.Ordinal);

    public string CloseLabel => localizer.Get("inbox.close.button");

    public string CloseCancelLabel => localizer.Get("inbox.close.cancel");

    public string CloseRetryLabel => localizer.Get("inbox.close.retry");

    public string OpenFolderLabel => localizer.Get("wsDetail.openFolder");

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
        string[] prompts = [.. row.Others.Prepend(row.Item).OfType<PermissionItem>().Select(p => p.Permission.Ask.RequestId)];
        var countdown = prompts.Select(id => _countdowns?.Of(state, id, view.UndoAutomationId)).FirstOrDefault(c => c is not null);
        var error = prompts.Select(id => state.QuestionDrafts.GetValueOrDefault(id)?.SendError).FirstOrDefault(e => e is not null);
        return (T)(plain with
        {
            StateKey = WorkRowTexts.StateKey(row),
            StateText = countdown is null ? WorkRowTexts.State(localizer, row) : localizer.Get("ask.willSendState"),
            IsWaiting = row.IsWaiting,
            ReasonText = error is null ? WorkRowTexts.Reason(localizer, row) : localizer.Format("ask.rowError", localizer.Get(error)),
            HasSendError = error is not null,
            Countdown = countdown,
            OtherText = WorkRowTexts.Others(localizer, row),
            LastText = row.Pause is { } pause ? AgentPauseTexts.InList(localizer, time, pause) : null,
            LastLine = row is { IsWaiting: false, Attention: { Rule: AttentionRule.Working, Status: var status } } ? _lastLines.Of(state, row.WorkspaceId!, status) : null,
            ToClose = row.Item as CloseItem,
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
            CloseStrip = view.CanClose ? state.Close?.Strip : null,
            IsRestarting = state.IsRestarting,
            CloseError = view.CanClose ? state.Close?.Error : null,
            RestartError = view.CanRestart ? state.RestartError : null,
        });
    }

    /// <summary>A row that is gone, or whose button is, forgets what was begun on it, but not a close that runs.</summary>
    internal void KeepOnly<T>(IReadOnlyList<T> rows, Func<T, string> keyOf)
        where T : WorkRowView
    {
        _lastLines.KeepOnly(rows.Select(r => r.LastLine));
        foreach (var gone in _states.Keys.Except(rows.Where(r => r.CanClose || r.CanRestart).Select(keyOf)).Where(k => !IsClosing(k)).ToList())
        {
            _states.Remove(gone);
        }
    }

    public void Clear()
    {
        _states.Clear();
        _lastLines.KeepOnly([]);
        _countdowns?.Release();
    }

    /// <summary>收尾 and 重試: reads the uncommitted files of the row's workspace and asks for the confirmation in the row.</summary>
    internal Task AskToCloseAsync(string key, string? repository, WorkRowView row)
    {
        if (closer is null || row.ToClose is not { } item || IsClosing(key))
        {
            return Task.CompletedTask;
        }

        var workspace = item.Workspace;
        var flow = new CloseFlow(closer, localizer, notifications, new(repository, workspace.Id, workspace.Path, row.Title, item.BaseBranch), changed);
        _states[key] = new RowState { Close = flow };
        return flow.AskAsync();
    }

    public void CancelClose(string key) => Change(key, state => state.Close is { IsClosing: true } ? state : new RowState());

    /// <summary>確定收尾 and 仍要刪除並收尾: closes the workspace in its own repository; the app stays where it is.</summary>
    public Task ConfirmCloseAsync(string key) => StateOf(key).Close?.ConfirmAsync() ?? Task.CompletedTask;

    /// <summary>開啟資料夾 of the confirmation, which stays.</summary>
    public void OpenFolder(WorkRowView row)
    {
        if (row.ToClose is { } item)
        {
            folders?.Open(item.Workspace.Path);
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

    private bool IsClosing(string key) => StateOf(key).Close is { IsClosing: true };

    private RowState StateOf(string key) => _states.GetValueOrDefault(key) ?? new RowState();

    private void Change(string key, Func<RowState, RowState> change)
    {
        _states[key] = change(StateOf(key));
        changed();
    }

    private sealed record RowState
    {
        public CloseFlow? Close { get; init; }

        public bool IsRestarting { get; init; }

        public string? RestartError { get; init; }
    }
}
