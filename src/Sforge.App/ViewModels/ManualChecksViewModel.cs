using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;

namespace Sforge.App.ViewModels;

/// <summary>What the line below the manual cards says about the lead.</summary>
public enum CheckHandoffState
{
    /// <summary>Cards are left to judge.</summary>
    Open,

    Sending,

    /// <summary>已通知 lead.</summary>
    Delivered,

    /// <summary>The message could not be sent: 再通知一次.</summary>
    NotDelivered,

    /// <summary>The app has no session of the workspace: a button says that it starts an agent.</summary>
    NoSession,

    /// <summary>The lead runs in a terminal: a sentence to copy, no start button (terminal-lead decision).</summary>
    Terminal,

    /// <summary>The lead was last in a terminal and is idle, or its terminal is closed: the sentence first, starting an agent second (idle-terminal-lead decision).</summary>
    TerminalIdle,
}

/// <summary>The manual cases of one workspace and what the lead was told; one instance serves every screen that shows them.</summary>
public sealed partial class ManualChecksViewModel : ObservableObject
{
    private static readonly string[] HandoffProperties =
        [nameof(HandoffState), nameof(HandoffTitle), nameof(HandoffText), nameof(HandoffMessage), nameof(CopyText), nameof(IsHandoffShown),
        nameof(StartAgentText), nameof(CanRetryHandoff), nameof(CanStartAgent), nameof(CanCopyHandoff)];

    private readonly ManualCheckDesk _desk;
    private readonly RepositoryHome _home;
    private readonly ObservableCollection<ManualCheckCardViewModel> _cards = [];

    // verify.json has one writer at a time.
    private readonly SemaphoreSlim _writer = new(1);

    private string? _worktree;
    private bool _isInSight;
    private DateTimeOffset _evidenceReadAt;

    // Of a CLI that is too old; null while it is not known.
    private string? _oldCliVersion;

    // A record was refused because HEAD moved: until the hub reads a new HEAD, From stands for To.
    private (string From, string To)? _moved;

    // A verdict was recorded that the lead has not been told.
    private bool _hasNews;
    private bool _isSending;

    // The HEAD at which the lead was told, the sentence was copied, or the disk refused the handoff file.
    private string? _toldAt;
    private string? _copiedAt;
    private string? _unsavedAt;
    private bool _copyFailed;

    internal ManualChecksViewModel(ManualCheckDesk desk, RepositoryHome home, string workspaceId)
    {
        _desk = desk;
        _home = home;
        WorkspaceId = workspaceId;
        Update();
    }

    public string WorkspaceId { get; }

    public string? Repository => _home.Repository;

    public ManualCheckTexts Texts => _desk.Texts;

    /// <summary>The manual cases in req order.</summary>
    public IReadOnlyList<ManualCheckCardViewModel> Cards => _cards;

    /// <summary>The first card to judge, for 開始驗收; null when none is left.</summary>
    public ManualCheckCardViewModel? FirstOpen => _cards.FirstOrDefault(c => !c.IsDecided);

    /// <summary>The version that HEAD has now, as far as the app knows; null before it was read.</summary>
    internal string? Head { get; private set; }

    /// <summary>The HEAD of the hub's results, which <see cref="Head"/> may be ahead of.</summary>
    internal string? ReadHead { get; private set; }

    /// <summary>True in the phases in which manual cases are judged (manual-phases decision).</summary>
    internal bool IsVerifying { get; private set; }

    /// <summary>False once the CLI is known to be too old.</summary>
    internal bool IsCliSupported { get; private set; } = true;

    /// <summary>Why nothing can be judged with the CLI, which version it is when that is known, and what is needed (old-cli-version decision).</summary>
    internal string CliTooOldText =>
        _oldCliVersion is { } version ? _desk.Localizer.Format("manualCheck.tooOld.version", version) : Text("manualCheck.tooOld.text");

    internal ManualCheckDesk Desk => _desk;

    public CheckHandoffState HandoffState =>
        _cards.Any(c => !c.IsDecided) || _cards.Count == 0 || Head is null ? CheckHandoffState.Open
        : _isSending ? CheckHandoffState.Sending
        : IsUndelivered ? IsLeadInTerminal ? CheckHandoffState.Terminal
            : HasSession ? CheckHandoffState.NotDelivered
            : WasLeadInTerminal ? CheckHandoffState.TerminalIdle
            : CheckHandoffState.NoSession
        : _copiedAt == Head ? IsLeadInTerminal || HasSession ? CheckHandoffState.Terminal : CheckHandoffState.TerminalIdle
        : CheckHandoffState.Delivered;

    /// <summary>The line's bold first line; null when one line says it.</summary>
    public string? HandoffTitle => HandoffState switch
    {
        CheckHandoffState.NotDelivered => Text("manualCheck.handoff.notDelivered.title"),
        CheckHandoffState.NoSession => Text("manualCheck.handoff.noSession.title"),
        CheckHandoffState.Terminal or CheckHandoffState.TerminalIdle => Text("manualCheck.handoff.terminal.title"),
        _ => null,
    };

    public string HandoffText => HandoffState switch
    {
        CheckHandoffState.Open => _desk.Localizer.Format("manualCheck.handoff.open", _cards.Count(c => !c.IsDecided)),
        CheckHandoffState.Sending => _desk.Localizer.Format("manualCheck.handoff.sending", Tally()),
        CheckHandoffState.NotDelivered => _desk.Localizer.Format(
            "manualCheck.handoff.notDelivered", Tally(), DecisionGroupViewModel.FailureReason(_home, WorkspaceId, _desk.Localizer)),
        CheckHandoffState.NoSession => _desk.Localizer.Format("manualCheck.handoff.noSession", Tally()),
        CheckHandoffState.Terminal or CheckHandoffState.TerminalIdle when _copyFailed => Text("clipboard.failed"),
        CheckHandoffState.Terminal => Text("manualCheck.handoff.terminal"),
        CheckHandoffState.TerminalIdle => Text("manualCheck.handoff.terminalIdle"),
        // Results of an earlier run of the app: whether the lead heard them is not known.
        _ => _desk.Localizer.Format(_toldAt == Head ? "manualCheck.handoff.delivered" : "manualCheck.handoff.done", Tally()),
    };

    /// <summary>The sentence to copy for a lead in a terminal; null otherwise.</summary>
    public string? HandoffMessage =>
        CanCopyHandoff ? _desk.Localizer.Format("manualCheck.handoff.sentence", Tally()) : null;

    /// <summary>複製, or 已複製 once the sentence is on the clipboard.</summary>
    public string CopyText => Text(_copiedAt is not null && _copiedAt == Head ? "manualCheck.handoff.copied" : "manualCheck.handoff.copy");

    /// <summary>False before the first case can be judged, and without manual cases.</summary>
    public bool IsHandoffShown => IsVerifying && _cards.Count > 0;

    private WorkspaceDetail? Detail => _home.State?.Details.GetValueOrDefault(WorkspaceId);

    private bool IsUndelivered => Head is { } head && (Detail?.Handoff.Head == head || _unsavedAt == head);

    private bool IsLeadInTerminal => _home.State is { } state && WorkspaceSessions.IsTerminalAgentActive(state, WorkspaceId);

    // Also the lead whose terminal is closed: the list cannot tell it from an idle one. Without names only the time says that there was one.
    private bool WasLeadInTerminal => _home.State is { } state
        && state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, WorkspaceId, StringComparison.Ordinal)) is { } workspace
        && (workspace.Sessions is not null || workspace.ActivityUpdatedAt is not null)
        && WorkspaceSessions.TerminalAgentOf(state, workspace) is not null;

    private bool HasSession => _home.State is { } state && WorkspaceSessions.Find(state, WorkspaceId) is not null;

    /// <summary>What the button that starts an agent says.</summary>
    public string StartAgentText => HandoffState == CheckHandoffState.TerminalIdle ? Texts.StartAgentInstead : Texts.StartAgent;

    public bool CanRetryHandoff => HandoffState == CheckHandoffState.NotDelivered;

    public bool CanStartAgent => HandoffState is CheckHandoffState.NoSession or CheckHandoffState.TerminalIdle;

    public bool CanCopyHandoff => HandoffState is CheckHandoffState.Terminal or CheckHandoffState.TerminalIdle;

    [RelayCommand(CanExecute = nameof(CanRetryHandoff))]
    private Task RetryHandoffAsync() => CanRetryHandoff ? TellAsync(startsAgent: false) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanStartAgent))]
    private Task StartAgentAsync() => CanStartAgent ? TellAsync(startsAgent: true) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanCopyHandoff))]
    private void CopyHandoff()
    {
        if (!CanCopyHandoff || HandoffMessage is not { } message)
        {
            return;
        }

        _copyFailed = !_desk.Clipboard.TrySetText(message);
        if (!_copyFailed)
        {
            _copiedAt = Head;
            Settle();
        }

        Update();
    }

    /// <summary>The cards came into sight: each one stays on the version HEAD has now (pinned-version decision).</summary>
    public void Enter()
    {
        _isInSight = true;
        _evidenceReadAt = default;
        Update();
        if (IsVerifying && _cards.Count > 0)
        {
            _ = CheckCliAsync();
        }
    }

    /// <summary>The cards went out of sight: a pending 通過 is written now (leave-scope decision).</summary>
    public Task LeaveAsync()
    {
        _isInSight = false;
        return WritePendingAsync();
    }

    /// <summary>Writes the pending verdicts now; completes when these and the ones already on their way are written.</summary>
    internal Task WritePendingAsync() => Task.WhenAll(_cards.Select(c => c.WritePendingAsync()));

    /// <summary>Asks the CLI again whether it can bind a result to a commit.</summary>
    internal async Task CheckCliAsync()
    {
        var isSupported = await _desk.Recorder.IsSupportedAsync(Repository).ConfigureAwait(true);
        if (!isSupported)
        {
            _oldCliVersion = await _desk.Recorder.VersionAsync(Repository).ConfigureAwait(true);
        }

        // Together, so the message is read out once.
        IsCliSupported = isSupported;
        Update();
    }

    /// <summary>Writes one verdict of a card, after the ones before it.</summary>
    internal async Task<CheckRecordResult> RecordAsync(string caseId, CheckVerdict verdict, string commit, string? note)
    {
        await _writer.WaitAsync().ConfigureAwait(true);
        try
        {
            var result = _worktree is { } worktree
                ? await _desk.Recorder.RecordAsync(Repository, worktree, caseId, verdict, commit, note).ConfigureAwait(true)
                : new CheckRecordResult(CheckRecordStatus.Failed, Message: Text("manualCheck.gone"));
            switch (result)
            {
                case { Status: CheckRecordStatus.Recorded }:
                    _hasNews = true;
                    _copiedAt = null;
                    break;
                case { Status: CheckRecordStatus.HeadMoved, Head: { } head } when ReadHead is { } read && commit == Head:
                    _moved = (read, head);
                    break;
                case { Status: CheckRecordStatus.CliTooOld }:
                    _oldCliVersion = await _desk.Recorder.VersionAsync(Repository).ConfigureAwait(true);
                    IsCliSupported = false;
                    break;
            }

            IsCliSupported |= result.Status is CheckRecordStatus.Recorded or CheckRecordStatus.HeadMoved;
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new CheckRecordResult(CheckRecordStatus.Failed, Message: ex.Message);
        }
        finally
        {
            _writer.Release();
        }
    }

    /// <summary>The app reads the new result, or the new HEAD, without waiting for the watcher.</summary>
    internal void ReadAgain()
    {
        if (_home.IsCurrent)
        {
            // The source never throws: a failed read reaches the hub.
            _ = _desk.Details.RefreshDetailAsync(WorkspaceId);
        }
    }

    /// <summary>Follows the hub, then tells the lead when the last case was judged.</summary>
    internal void Update()
    {
        var state = _home.State;
        var workspace = state?.Workspaces.FirstOrDefault(w => string.Equals(w.Id, WorkspaceId, StringComparison.Ordinal));
        var detail = Detail;
        _worktree = workspace?.Path ?? _worktree;
        IsVerifying = workspace is not null && WorkspaceAttention.IsVerifying(workspace.Phase);
        ReadHead = detail?.Verify?.Head is { Length: > 0 } head ? head : null;
        if (_moved is { } moved && moved.From != ReadHead)
        {
            _moved = null;
        }

        Head = _moved?.To ?? ReadHead;
        var readsEvidence = detail is not null && detail.ReadAt != _evidenceReadAt;
        _evidenceReadAt = detail?.ReadAt ?? _evidenceReadAt;

        var cards = new List<ManualCheckCardViewModel>();
        foreach (var (id, item, verification) in ManualCases(detail))
        {
            var card = _cards.FirstOrDefault(c => c.Id == id) ?? new ManualCheckCardViewModel(this, id);
            card.Follow(item, verification, _isInSight, readsEvidence || !_cards.Contains(card) ? _worktree : null);
            cards.Add(card);
        }

        // A failed read has no cases; the cards keep what they hold until the next one.
        if (detail?.Req is not null || detail?.Verify is not null)
        {
            Collections.Sync(_cards, cards);
        }

        ShowHandoff();
        if (_hasNews && !_isSending && HandoffState != CheckHandoffState.Open)
        {
            _ = TellAsync(startsAgent: false);
        }
    }

    // The cases of the req, then those that only have results.
    private static IEnumerable<(string Id, CaseView? Item, CaseVerification? Verification)> ManualCases(WorkspaceDetail? detail)
    {
        var acceptance = detail?.Req?.Acceptance ?? [];
        var verified = detail?.Verify?.Cases ?? [];
        return acceptance
            .Select(c => (c.Id, (CaseView?)c, verified.FirstOrDefault(v => v.Id == c.Id)))
            .Concat(verified.Where(v => !acceptance.Any(c => c.Id == v.Id)).Select(v => (v.Id, (CaseView?)null, (CaseVerification?)v)))
            .Where(c => WorkspaceAttention.IsManual(c.Item2?.Level ?? c.Item3?.Level));
    }

    // Stored before it is sent, and removed once it is delivered: a crash in between still shows as undelivered.
    private async Task TellAsync(bool startsAgent)
    {
        _hasNews = _copyFailed = false;
        _toldAt = _copiedAt = null;
        var head = Head!;
        var handoff = new CheckHandoff(head, _desk.Time.GetUtcNow());
        _unsavedAt = _worktree is { } worktree && _desk.TryStore(worktree, handoff) ? null : head;
        var sent = false;
        if (startsAgent || (!_desk.IsEnding && HasSession && !IsLeadInTerminal))
        {
            _isSending = true;
            ShowHandoff();
            try
            {
                sent = await _desk.Conversations.SendAsync(Repository, WorkspaceId, Report(head)).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The line says that the lead did not get it.
            }

            _isSending = false;
        }

        if (sent)
        {
            _toldAt = head;
            Settle();
        }
        else
        {
            _desk.Hub.Apply(new CheckHandoffChanged(Repository, WorkspaceId, handoff, _desk.Time.GetUtcNow()));
        }

        Update();
    }

    // The lead knows: the workspace does not wait for the developer any more because of this.
    private void Settle()
    {
        _unsavedAt = null;
        if (_worktree is { } worktree)
        {
            _desk.TryStore(worktree, CheckHandoff.None);
        }

        _desk.Hub.Apply(new CheckHandoffChanged(Repository, WorkspaceId, CheckHandoff.None, _desk.Time.GetUtcNow()));
    }

    private string Report(string head) => string.Join('\n',
    [
        _desk.Localizer.Format("manualCheck.report.title", ManualCheckCardViewModel.Short(head)),
        .. _cards.Select(c => c.ReportLine()),
        Text("manualCheck.report.end"),
    ]);

    private string Tally()
    {
        var passed = _cards.Count(c => c.Result == CaseResult.Pass);
        var failed = _cards.Count - passed;
        return failed == 0 ? _desk.Localizer.Format("manualCheck.tally.passed", passed)
            : passed == 0 ? _desk.Localizer.Format("manualCheck.tally.failed", failed)
            : _desk.Localizer.Format("manualCheck.tally.both", passed, failed);
    }

    private string Text(string key) => _desk.Localizer.Get(key);

    private void ShowHandoff()
    {
        foreach (var property in HandoffProperties)
        {
            OnPropertyChanged(property);
        }

        RetryHandoffCommand.NotifyCanExecuteChanged();
        StartAgentCommand.NotifyCanExecuteChanged();
        CopyHandoffCommand.NotifyCanExecuteChanged();
    }
}
