using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;

namespace Sforge.App.ViewModels;

/// <summary>What the card of a manual case shows (card-design decision, mockup manual-check-card-v1).</summary>
public enum ManualCheckState
{
    /// <summary>The phase is before verify: nothing to check yet.</summary>
    LaterPhase,

    /// <summary>等你檢查: 不通過… and 通過 are offered.</summary>
    Waiting,

    /// <summary>不通過… is open: 你看到什麼 must be filled in.</summary>
    WritingFailure,

    /// <summary>已記為通過 · 復原: written after 5 s, or as soon as the card is out of sight.</summary>
    PassPending,

    Recording,

    Passed,

    Failed,

    /// <summary>An agent recorded FAIL: it waits for the agent, not for the developer.</summary>
    FailedByAgent,

    /// <summary>改判…: the recorded result stays until another one is written.</summary>
    Rejudging,

    /// <summary>程式已更新，請重新檢查: HEAD is not the version of the card.</summary>
    Stale,

    /// <summary>The verdict was not written; the message stays until a retry works or the developer closes it.</summary>
    RecordFailed,

    /// <summary>The sforge CLI cannot bind a result to a commit.</summary>
    CliTooOld,
}

/// <summary>A step: what to do and what to see. <see cref="See"/> is null for a step without <c>-&gt;</c>.</summary>
public sealed record ManualStepViewModel(int Number, string Do, string? See);

/// <summary>A file of <c>.sforge/evidence/&lt;case&gt;/</c>.</summary>
public sealed record EvidenceFileViewModel(string Name, string Path)
{
    private static readonly HashSet<string> ImageExtensions = new([".png", ".jpg", ".jpeg", ".gif", ".bmp"], StringComparer.OrdinalIgnoreCase);

    /// <summary>True for a screenshot, which the card shows small.</summary>
    public bool IsImage => ImageExtensions.Contains(System.IO.Path.GetExtension(Path));

    /// <summary>The place in the list, from 1: the end of the AutomationId.</summary>
    public int Number { get; init; }

    /// <summary>The line below the name: "截圖", or "記錄檔 · 14 KB".</summary>
    public string Detail { get; init; } = string.Empty;

    /// <summary>The name and the line below it, for UI Automation.</summary>
    public string AutomationName { get; init; } = Name;
}

/// <summary>
/// The card of one manual case. It knows no page, so 驗收 and the lists show the same card (reusable-card decision).
/// </summary>
public sealed partial class ManualCheckCardViewModel : ObservableObject
{
    // Everything a change of the state may change; not Seen, which only the developer changes while typing.
    private static readonly string[] Shown =
    [
        nameof(State), nameof(Result), nameof(ResultText), nameof(ByText), nameof(CommitText), nameof(IsCommitShown), nameof(Given), nameof(Steps), nameof(HasSteps),
        nameof(EvidenceKind), nameof(Observation), nameof(ObservationMeta), nameof(EvidenceFiles), nameof(HasFiles), nameof(HasEvidence), nameof(EvidenceTitle),
        nameof(Note), nameof(StaleText), nameof(StaleDetail), nameof(RepinText), nameof(ErrorTitle), nameof(ErrorText), nameof(StatusText), nameof(CountdownText),
        nameof(IsNeeded), nameof(CanJudge), nameof(IsWriting), nameof(IsUndoShown), nameof(IsSeenShown), nameof(CanRejudge), nameof(CanCloseError), nameof(IsRejudging), nameof(HasActions), nameof(HasFooter),
        nameof(AutomationName),
    ];

    private readonly ManualChecksViewModel _checks;

    private CaseView? _case;
    private CaseVerification? _verification;
    private Step _step;

    // The version the developer inspects, from the first time the card was in sight; null before that.
    private string? _pin;

    // 改判… was pressed: what is written next replaces a result, and giving up goes back to it.
    private bool _isRejudging;

    // The verdict that is pending, on its way, or was not written.
    private CheckVerdict _verdict;
    private string? _error;

    // A pending 通過 was dropped because the version moved.
    private bool _hasDroppedPass;

    private ITimer? _undoTimer;
    private int _secondsLeft;
    private Task _writing = Task.CompletedTask;

    // The verdict of this run, which counts until the hub has read it back.
    private Outcome? _written;

    // What the agent saw last; a verdict replaces it in the CLI's list.
    private LatestResult? _observation;

    internal ManualCheckCardViewModel(ManualChecksViewModel checks, string id)
    {
        _checks = checks;
        Id = id;
    }

    // What the developer is doing on the card; the state also depends on the hub.
    private enum Step
    {
        None,
        Writing,
        Undo,
        Recording,
        Error,
        Rejudge,
    }

    private sealed record Outcome(CaseResult Result, bool IsByDeveloper, string By, string? Note, string Commit, DateTimeOffset At);

    public string Id { get; }

    public ManualCheckTexts Texts => _checks.Texts;

    public ManualCheckState State =>
        _step == Step.Recording ? ManualCheckState.Recording
        : _checks.IsVerifying && IsStale ? ManualCheckState.Stale
        : !_checks.IsCliSupported && _checks.IsVerifying && (_step is Step.Writing or Step.Rejudge || (_step == Step.None && Current is null)) ? ManualCheckState.CliTooOld
        : _step switch
        {
            Step.Undo => ManualCheckState.PassPending,
            Step.Error => ManualCheckState.RecordFailed,
            Step.Writing => ManualCheckState.WritingFailure,
            Step.Rejudge => ManualCheckState.Rejudging,
            _ => Current switch
            {
                { Result: CaseResult.Pass } => ManualCheckState.Passed,
                { IsByDeveloper: true } => ManualCheckState.Failed,
                { } => ManualCheckState.FailedByAgent,
                null => _checks.IsVerifying ? ManualCheckState.Waiting : ManualCheckState.LaterPhase,
            },
        };

    /// <summary>What the result chip says: while another one is judged or written, the result that stands.</summary>
    public CaseResult Result => State switch
    {
        ManualCheckState.PassPending => CaseResult.Pass,
        ManualCheckState.LaterPhase => CaseResult.LaterPhase,
        ManualCheckState.Stale => CaseResult.WaitingForYou,
        _ => Current?.Result ?? CaseResult.WaitingForYou,
    };

    public string ResultText => Text(Result switch
    {
        CaseResult.Pass => "wsChecks.result.pass",
        CaseResult.Fail => "wsChecks.result.fail",
        CaseResult.Inconclusive => "wsChecks.result.inconclusive",
        CaseResult.LaterPhase => "wsChecks.result.later",
        _ => "wsChecks.result.waiting",
    });

    /// <summary>Who judged and when: "你 · 剛剛"; null without a result.</summary>
    public string? ByText => ShownOutcome is { } outcome
        ? _checks.Desk.Localizer.Format("wsChecks.by", outcome.IsByDeveloper ? Text("manualCheck.you") : outcome.By, Ago(outcome.At))
        : null;

    /// <summary>The short commit the card is about (CheckCommit); it changes only through <see cref="RepinCommand"/>.</summary>
    public string CommitText => Commit is { } commit ? Short(commit) : string.Empty;

    public bool IsCommitShown => Commit is not null && State != ManualCheckState.LaterPhase;

    public string? Given => string.IsNullOrWhiteSpace(_case?.Given) ? null : _case.Given;

    public IReadOnlyList<ManualStepViewModel> Steps { get; private set; } = [];

    public bool HasSteps => Steps.Count > 0;

    /// <summary>The kind of evidence that the case asks for, as the req file names it.</summary>
    public string? EvidenceKind => string.IsNullOrWhiteSpace(_case?.Evidence) ? null : _case.Evidence;

    /// <summary>What the agent saw: the note of its last INCONCLUSIVE; null without one.</summary>
    public string? Observation => string.IsNullOrWhiteSpace(_observation?.Note) ? null : _observation.Note;

    /// <summary>"agent · 12 分鐘前 · 版本 3f2a91c", and that the version is an old one; null without an observation.</summary>
    public string? ObservationMeta => Observation is not null && _observation is { } seen
        ? _checks.Desk.Localizer.Format(
            seen.Commit == Commit ? "manualCheck.observed" : "manualCheck.observedOld", seen.By, Ago(seen.RecordedAt), Short(seen.Commit))
        : null;

    public IReadOnlyList<EvidenceFileViewModel> EvidenceFiles { get; private set; } = [];

    public bool HasFiles => EvidenceFiles.Count > 0;

    public bool HasEvidence => Observation is not null || EvidenceFiles.Count > 0;

    /// <summary>"agent 的觀察與證據（2 張截圖、1 個記錄檔）".</summary>
    public string EvidenceTitle
    {
        get
        {
            var images = EvidenceFiles.Count(f => f.IsImage);
            var others = EvidenceFiles.Count - images;
            return images > 0 && others > 0 ? _checks.Desk.Localizer.Format("manualCheck.evidence.both", Images(images), Others(others))
                : images > 0 ? _checks.Desk.Localizer.Format("manualCheck.evidence.one", Images(images))
                : others > 0 ? _checks.Desk.Localizer.Format("manualCheck.evidence.one", Others(others))
                : Text("manualCheck.evidence");
        }
    }

    /// <summary>True while the observation and the files are unfolded; the card stays as the developer left it.</summary>
    [ObservableProperty]
    private bool _isEvidenceOpen;

    /// <summary>The developer's or the agent's note of a failed case.</summary>
    public string? Note => _step != Step.Writing && ShownOutcome is { Result: not CaseResult.Pass, Note: { } note } && !string.IsNullOrWhiteSpace(note) ? note : null;

    /// <summary>你看到什麼: kept while the card is closed, stale or could not be written.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SeenHint))]
    [NotifyCanExecuteChangedFor(nameof(SendFailCommand))]
    private string _seen = string.Empty;

    public string SeenHint => Text(string.IsNullOrWhiteSpace(Seen) ? "manualCheck.seenHint.empty" : "manualCheck.seenHint.keys");

    /// <summary>程式已更新 with both short commits; null unless <see cref="ManualCheckState.Stale"/>.</summary>
    public string? StaleText => StaleDetail is { } detail ? _checks.Desk.Localizer.Format("manualCheck.stale.all", Texts.StaleTitle, detail) : null;

    /// <summary>What became of the check so far, and the two commits; null unless <see cref="ManualCheckState.Stale"/>.</summary>
    public string? StaleDetail => State == ManualCheckState.Stale
        ? _checks.Desk.Localizer.Format(
            "manualCheck.stale.text",
            _step == Step.Writing ? Text("manualCheck.stale.draft")
                : _hasDroppedPass ? Text("manualCheck.stale.dropped")
                : OutcomeAt(_pin) is { } old ? _checks.Desk.Localizer.Format("manualCheck.stale.old", OldResultText(old.Result))
                : string.Empty,
            CommitText,
            Short(_checks.Head!))
        : null;

    /// <summary>改為檢查 &lt;the new short commit&gt;; null unless <see cref="ManualCheckState.Stale"/>.</summary>
    public string? RepinText => State == ManualCheckState.Stale ? _checks.Desk.Localizer.Format("manualCheck.repin", Short(_checks.Head!)) : null;

    public string? ErrorTitle => State switch
    {
        ManualCheckState.RecordFailed => Text("manualCheck.error"),
        ManualCheckState.CliTooOld => Text("manualCheck.tooOld"),
        _ => null,
    };

    /// <summary>What was not written and why; null without a failure.</summary>
    public string? ErrorText => State switch
    {
        ManualCheckState.RecordFailed => _checks.Desk.Localizer.Format("manualCheck.error.text", OldResultText(ResultOf(_verdict)), _error ?? string.Empty),
        ManualCheckState.CliTooOld => _checks.CliTooOldText,
        _ => null,
    };

    public string? StatusText => State switch
    {
        ManualCheckState.PassPending => Text("manualCheck.status.pending"),
        ManualCheckState.Recording => Text("manualCheck.status.recording"),
        ManualCheckState.Rejudging => Text("manualCheck.status.rejudge"),
        _ => null,
    };

    /// <summary>"· 3 秒後寫入" beside 已記為通過; null otherwise.</summary>
    public string? CountdownText => State == ManualCheckState.PassPending ? _checks.Desk.Localizer.Format("manualCheck.status.countdown", _secondsLeft) : null;

    /// <summary>True while the case waits for the developer: the card has the orange border.</summary>
    public bool IsNeeded => Result == CaseResult.WaitingForYou;

    /// <summary>不通過… and 通過 are offered.</summary>
    public bool CanJudge => State is ManualCheckState.Waiting or ManualCheckState.Rejudging;

    /// <summary>保留原結果 is offered.</summary>
    public bool IsRejudging => State == ManualCheckState.Rejudging;

    /// <summary>取消 and 送出不通過 are offered.</summary>
    public bool IsWriting => State == ManualCheckState.WritingFailure;

    public bool IsUndoShown => State == ManualCheckState.PassPending;

    /// <summary>The text stays on a stale card, where it can be edited but not sent.</summary>
    public bool IsSeenShown => IsWriting || (State == ManualCheckState.Stale && _step == Step.Writing);

    /// <summary>改判… is for the developer's own results (rejudge decision).</summary>
    public bool CanRejudge => _step == Step.None && _checks is { IsVerifying: true, IsCliSupported: true } && !IsStale && Current is { IsByDeveloper: true };

    public bool CanCloseError => State == ManualCheckState.RecordFailed;

    /// <summary>The line with the state of the verdict and its buttons is shown.</summary>
    public bool HasActions => CanJudge || CanRejudge || StatusText is not null;

    /// <summary>False when nothing can be done on the card.</summary>
    public bool HasFooter => HasActions || IsSeenShown || StaleText is not null || ErrorText is not null;

    /// <summary>What a screen reader reads for the card.</summary>
    public string AutomationName => _checks.Desk.Localizer.Format("manualCheck.name", Id, ResultText);

    /// <summary>True when the case has a result at HEAD that needs nothing more from the developer.</summary>
    internal bool IsDecided => _step == Step.None && !IsStale && Current is not null;

    private string? Commit => _pin ?? _checks.Head;

    private bool IsStale => _pin is not null && _checks.Head is { } head && _pin != head;

    private Outcome? Current => IsStale ? null : OutcomeAt(Commit);

    private Outcome? ShownOutcome => State == ManualCheckState.PassPending ? null : Current;

    private bool CanPass => _checks.IsVerifying && Commit is not null && State is ManualCheckState.Waiting or ManualCheckState.Rejudging or ManualCheckState.WritingFailure;

    private bool CanFail => CanJudge && Commit is not null;

    private bool CanSendFail => IsWriting && Commit is not null && !string.IsNullOrWhiteSpace(Seen);

    private bool CanRepin => State == ManualCheckState.Stale;

    private bool CanRetry => State is ManualCheckState.RecordFailed or ManualCheckState.CliTooOld;

    internal static string Short(string commit) => commit[..Math.Min(7, commit.Length)];

    /// <summary>通過: written after the time of 復原.</summary>
    [RelayCommand(CanExecute = nameof(CanPass))]
    private Task PassAsync()
    {
        if (!CanPass)
        {
            return Task.CompletedTask;
        }

        // Only one verdict at a time can be undone (one-countdown decision).
        _ = _checks.WritePendingAsync();
        _step = Step.Undo;
        _verdict = CheckVerdict.Pass;
        _secondsLeft = (int)ManualCheckDesk.UndoTime.TotalSeconds;
        ITimer? timer = null;
        timer = _checks.Desk.Time.CreateTimer(_ => _checks.Desk.OnContext(() => Tick(timer)), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _undoTimer = timer;
        timer.Change(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        _checks.Update();
        return Task.CompletedTask;
    }

    /// <summary>復原 goes back to the case as it was: to check, or with its result.</summary>
    [RelayCommand(CanExecute = nameof(IsUndoShown))]
    private void Undo()
    {
        if (IsUndoShown)
        {
            StopTimer();
            Finish();
        }
    }

    [RelayCommand(CanExecute = nameof(CanFail))]
    private void Fail()
    {
        if (!CanFail)
        {
            return;
        }

        // Correcting a 不通過 starts from what was written.
        if (string.IsNullOrWhiteSpace(Seen) && Current is { Result: CaseResult.Fail, Note: { } note })
        {
            Seen = note;
        }

        _step = Step.Writing;
        _checks.Update();
    }

    [RelayCommand(CanExecute = nameof(IsWriting))]
    private void CancelFail()
    {
        if (IsWriting)
        {
            GoBack();
        }
    }

    [RelayCommand(CanExecute = nameof(CanSendFail))]
    private Task SendFailAsync() => CanSendFail ? Write(CheckVerdict.Fail) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanRejudge))]
    private void Rejudge()
    {
        if (CanRejudge)
        {
            _isRejudging = true;
            _step = Step.Rejudge;
            _checks.Update();
        }
    }

    /// <summary>保留原結果.</summary>
    [RelayCommand(CanExecute = nameof(IsRejudging))]
    private void CancelRejudge()
    {
        if (IsRejudging)
        {
            Finish();
        }
    }

    /// <summary>改為檢查: this card alone goes to the new version, so a case that was not looked at again is not taken along.</summary>
    [RelayCommand(CanExecute = nameof(CanRepin))]
    private void Repin()
    {
        if (CanRepin)
        {
            _pin = _checks.Head;
            _hasDroppedPass = false;
            _checks.Update();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRetry))]
    private Task RetryAsync() => State switch
    {
        ManualCheckState.RecordFailed => Write(_verdict),
        ManualCheckState.CliTooOld => _checks.CheckCliAsync(),
        _ => Task.CompletedTask,
    };

    [RelayCommand(CanExecute = nameof(CanCloseError))]
    private void CloseError()
    {
        if (!CanCloseError)
        {
            return;
        }

        if (_verdict == CheckVerdict.Fail)
        {
            _step = Step.Writing;
            _checks.Update();
        }
        else
        {
            GoBack();
        }
    }

    [RelayCommand]
    private void OpenEvidenceFile(EvidenceFileViewModel file)
    {
        if (file is not null)
        {
            _checks.Desk.Files.Open(file.Path);
        }
    }

    [RelayCommand]
    private void OpenEvidenceFolder()
    {
        if (EvidenceFiles is [var file, ..] && Path.GetDirectoryName(file.Path) is { } folder)
        {
            _checks.Desk.Folders.Open(folder);
        }
    }

    /// <summary>Takes over what the hub knows now. <paramref name="worktree"/> is null while the evidence did not change.</summary>
    internal void Follow(CaseView? item, CaseVerification? verification, bool isInSight, string? worktree)
    {
        if (!ReferenceEquals(item, _case))
        {
            _case = item;
            IReadOnlyList<ManualStepViewModel> steps = [.. (item?.Steps ?? []).Select(StepOf)];
            Steps = steps.SequenceEqual(Steps) ? Steps : steps;
        }

        _verification = verification;
        if (verification?.Latest is { } latest && WorkspaceAttention.IsObservation(latest))
        {
            _observation = latest;
        }

        if (worktree is not null)
        {
            IReadOnlyList<EvidenceFileViewModel> files =
                [.. _checks.Desk.Evidence.Files(worktree, Id).Select(FileOf)];
            EvidenceFiles = files.SequenceEqual(EvidenceFiles) ? EvidenceFiles : files;
        }

        if (isInSight && _checks.IsVerifying)
        {
            _pin ??= _checks.Head;
        }

        if (_checks.IsVerifying && IsStale)
        {
            DropWhatIsOfTheOldVersion();
        }

        if (_written is { } written && verification?.Latest is { } read && read.RecordedAt >= written.At)
        {
            _written = null;
        }

        Show();
    }

    /// <summary>Writes a pending 通過 now; completes when what is on its way is written.</summary>
    internal Task WritePendingAsync() => _step == Step.Undo ? Write(CheckVerdict.Pass) : _writing;

    /// <summary>"- m1：PASS" or "- m2：FAIL，The text is cut", for the lead.</summary>
    internal string ReportLine()
    {
        var word = Current?.Result switch { CaseResult.Pass => "PASS", CaseResult.Fail => "FAIL", _ => "INCONCLUSIVE" };
        return Note is { } note ? _checks.Desk.Localizer.Format("manualCheck.report.note", Id, word, note) : _checks.Desk.Localizer.Format("manualCheck.report.line", Id, word);
    }

    // A pass that is not written yet was given to the old version; what the developer is writing stays.
    private void DropWhatIsOfTheOldVersion()
    {
        _isRejudging = false;
        switch (_step)
        {
            case Step.Undo:
            case Step.Error when _verdict == CheckVerdict.Pass:
                StopTimer();
                _hasDroppedPass = true;
                _step = Step.None;
                break;
            case Step.Error:
                _step = Step.Writing;
                break;
            case Step.Rejudge:
                _step = Step.None;
                break;
        }
    }

    // A tick that was already on its way when the timer stopped does nothing.
    private void Tick(ITimer? timer)
    {
        if (_step != Step.Undo || !ReferenceEquals(timer, _undoTimer))
        {
            return;
        }

        _secondsLeft--;
        if (_secondsLeft > 0)
        {
            OnPropertyChanged(nameof(CountdownText));
        }
        else
        {
            _ = Write(CheckVerdict.Pass);
        }
    }

    private void StopTimer()
    {
        _undoTimer?.Dispose();
        _undoTimer = null;
    }

    private Task Write(CheckVerdict verdict) => _writing = WriteAsync(verdict);

    private async Task WriteAsync(CheckVerdict verdict)
    {
        StopTimer();
        var commit = Commit!;
        var note = verdict == CheckVerdict.Fail ? Seen.Trim() : null;
        var at = _checks.Desk.Time.GetUtcNow();
        _verdict = verdict;
        _error = null;
        _step = Step.Recording;
        _checks.Update();

        var result = await _checks.RecordAsync(Id, verdict, commit, note).ConfigureAwait(true);
        switch (result.Status)
        {
            case CheckRecordStatus.Recorded:
                _written = new Outcome(ResultOf(verdict), true, "developer", note, commit, at);
                _step = Step.None;
                _isRejudging = _hasDroppedPass = false;
                Seen = string.Empty;
                break;
            case CheckRecordStatus.HeadMoved:
                _step = verdict == CheckVerdict.Fail ? Step.Writing : Step.None;
                _hasDroppedPass = verdict == CheckVerdict.Pass;
                break;
            default:
                _step = Step.Error;
                _error = result.Status == CheckRecordStatus.CliTooOld ? _checks.CliTooOldText : result.Message;
                break;
        }

        _checks.Update();
        if (result.Status is CheckRecordStatus.Recorded or CheckRecordStatus.HeadMoved)
        {
            _checks.ReadAgain();
        }
    }

    private void GoBack()
    {
        _step = _isRejudging ? Step.Rejudge : Step.None;
        _checks.Update();
    }

    private void Finish()
    {
        _step = Step.None;
        _isRejudging = false;
        _checks.Update();
    }

    // The result that was given to a version; what an agent only saw is none.
    private Outcome? OutcomeAt(string? commit)
    {
        if (commit is null)
        {
            return null;
        }

        if (_written?.Commit == commit)
        {
            return _written;
        }

        return _verification?.Latest is { } latest
            && !WorkspaceAttention.IsObservation(latest)
            && (latest.Commit == commit || (_verification.AtHead && commit == _checks.ReadHead))
                ? new Outcome(
                    latest.Result switch
                    {
                        "PASS" or "PASS+NOTES" => CaseResult.Pass,
                        "FAIL" => CaseResult.Fail,
                        _ => CaseResult.Inconclusive,
                    },
                    WorkspaceAttention.IsDeveloper(latest),
                    latest.By,
                    latest.Note,
                    commit,
                    latest.RecordedAt)
                : null;
    }

    private void Show()
    {
        foreach (var property in Shown)
        {
            OnPropertyChanged(property);
        }

        foreach (var command in new IRelayCommand[]
        {
            PassCommand, UndoCommand, FailCommand, CancelFailCommand, SendFailCommand, RejudgeCommand, CancelRejudgeCommand, RepinCommand, RetryCommand, CloseErrorCommand,
        })
        {
            command.NotifyCanExecuteChanged();
        }
    }

    // "Press save -> A check mark shows".
    private static ManualStepViewModel StepOf(string step, int index)
    {
        var arrow = step.IndexOf("->", StringComparison.Ordinal);
        return arrow < 0
            ? new ManualStepViewModel(index + 1, step.Trim(), null)
            : new ManualStepViewModel(index + 1, step[..arrow].Trim(), step[(arrow + 2)..].Trim());
    }

    private EvidenceFileViewModel FileOf(string path, int index)
    {
        var file = new EvidenceFileViewModel(Path.GetFileName(path), path) { Number = index + 1 };
        var detail = file.IsImage ? Text("manualCheck.evidence.image")
            : _checks.Desk.Evidence.SizeOf(path) is { } size ? _checks.Desk.Localizer.Format("manualCheck.evidence.fileSize", SizeText(size))
            : Text("manualCheck.evidence.file");
        return file with { Detail = detail, AutomationName = _checks.Desk.Localizer.Format("manualCheck.name", file.Name, detail) };
    }

    // Rounded up, as Explorer does: a file with content is never 0 KB.
    private static string SizeText(long bytes) => bytes < 1024 * 1024
        ? string.Create(CultureInfo.InvariantCulture, $"{(bytes + 1023) / 1024} KB")
        : string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024):0.0} MB");

    private static CaseResult ResultOf(CheckVerdict verdict) => verdict == CheckVerdict.Pass ? CaseResult.Pass : CaseResult.Fail;

    private string OldResultText(CaseResult result) => Text(result switch
    {
        CaseResult.Pass => "wsChecks.result.pass",
        CaseResult.Fail => "wsChecks.result.fail",
        _ => "wsChecks.result.inconclusive",
    });

    private string Images(int count) => _checks.Desk.Localizer.Format("manualCheck.evidence.images", count);

    private string Others(int count) => _checks.Desk.Localizer.Format("manualCheck.evidence.files", count);

    private string Ago(DateTimeOffset at) => WorkspacesViewModel.Ago(_checks.Desk.Localizer, _checks.Desk.Time, at);

    private string Text(string key) => _checks.Desk.Localizer.Get(key);
}
