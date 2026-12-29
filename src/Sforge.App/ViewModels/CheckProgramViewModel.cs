using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Checks;

namespace Sforge.App.ViewModels;

/// <summary>What the line of the program above the manual cards says (mockup decision).</summary>
public enum CheckProgramState
{
    /// <summary>程式還沒開啟.</summary>
    Ready,

    /// <summary>The command runs and no window has shown yet.</summary>
    Opening,

    Running,

    /// <summary>The command ended well and left no window.</summary>
    Done,

    /// <summary>The program runs, of an older version than HEAD.</summary>
    Outdated,

    /// <summary>The program was asked to close and is still there after 5 s.</summary>
    NotClosing,

    /// <summary>The same, but it has no window any more: it went to the tray (window-gone decision).</summary>
    WindowGone,

    /// <summary>The command failed before a window showed.</summary>
    Failed,

    /// <summary>The program ended with an error after its window had shown.</summary>
    Crashed,
}

/// <summary>The program that the developer checks: opens it with the project's run command and follows it.</summary>
public sealed partial class CheckProgramViewModel : ObservableObject
{
    /// <summary>How long a program has to close before the line says that it did not (close-method decision).</summary>
    public static readonly TimeSpan CloseTime = TimeSpan.FromSeconds(5);

    // How often a run is looked at while there is one.
    private static readonly TimeSpan LookTime = TimeSpan.FromSeconds(0.5);

    // After the command has ended without a window: its program may still show one, or it left a build server that stays for minutes.
    private static readonly TimeSpan LingerTime = TimeSpan.FromSeconds(10);

    // The buttons first: the view then still knows which one had the focus.
    private static readonly string[] Properties =
        [nameof(Buttons), nameof(State), nameof(IsShown), nameof(Text), nameof(Detail), nameof(Command), nameof(TimeText), nameof(VersionText),
        nameof(OpenedVersionText), nameof(LastLine), nameof(Output), nameof(CanOpen), nameof(CanCancel), nameof(CanSwitch), nameof(HasFailed),
        nameof(CancelText), nameof(RetryText)];

    private readonly ManualChecksViewModel _checks;
    private readonly ManualCheckDesk _desk;

    // The last run; it is alive while _timer is set, and _ended says how it went afterwards.
    private Run? _run;
    private ITimer? _timer;
    private CheckProgramState _ended = CheckProgramState.Ready;

    internal CheckProgramViewModel(ManualChecksViewModel checks)
    {
        _checks = checks;
        _desk = checks.Desk;
    }

    public CheckProgramState State =>
        _timer is null || _run is not { } run ? _ended
        : run.AskedAt is { } asked && Now - asked >= CloseTime ? HasWindow ? CheckProgramState.NotClosing : CheckProgramState.WindowGone
        : run.ShownAt is null ? CheckProgramState.Opening
        : run.Commit is { } commit && _checks.Head is { } head && commit != head ? CheckProgramState.Outdated
        : CheckProgramState.Running;

    /// <summary>Changes whenever a button goes or comes.</summary>
    public object Buttons => (State, CanSwitch);

    /// <summary>False without a run command, without manual cases and before phase verify.</summary>
    public bool IsShown => Command is not null && _desk.Programs is not null && _checks.IsVerifying && _checks.Cards.Count > 0;

    /// <summary>ChecksProgramText.</summary>
    public string Text => T(State switch
    {
        CheckProgramState.Opening => "checkProgram.opening",
        CheckProgramState.Running => "checkProgram.running",
        CheckProgramState.Done => "checkProgram.done",
        CheckProgramState.Outdated => "checkProgram.outdated",
        CheckProgramState.NotClosing => "checkProgram.notClosing",
        CheckProgramState.WindowGone => "checkProgram.windowGone",
        CheckProgramState.Failed => "checkProgram.failed",
        CheckProgramState.Crashed => "checkProgram.crashed",
        _ => "checkProgram.ready",
    });

    /// <summary>ChecksProgramDetail; null when the state has none.</summary>
    public string? Detail => State switch
    {
        CheckProgramState.NotClosing => T("checkProgram.notClosing.text"),
        CheckProgramState.WindowGone => T("checkProgram.windowGone.text"),
        CheckProgramState.Failed when _run?.Error is { } error => F("checkProgram.failed.start", error),
        CheckProgramState.Failed => F("checkProgram.failed.text", ExitCode),
        CheckProgramState.Crashed => F("checkProgram.crashed.text", OpenTime(), ExitCode),
        _ => null,
    };

    /// <summary>ChecksProgramCommand: the command that 開啟程式 runs; null when the project has none.</summary>
    public string? Command => _checks.RunCommand;

    /// <summary>ChecksProgramTime while it opens; null otherwise.</summary>
    public string? TimeText => State == CheckProgramState.Opening ? F("checkProgram.time", (int)(Now - _run!.At).TotalSeconds) : null;

    /// <summary>A time of three digits: the line keeps its room.</summary>
    public string LongTimeText => F("checkProgram.time", 100);

    /// <summary>ChecksProgramVersion; null when nothing was opened.</summary>
    public string? VersionText => State switch
    {
        CheckProgramState.Running => OpenedVersionText,
        CheckProgramState.Done => F("checkProgram.version.done", Short(_run!.Commit), Clock),
        CheckProgramState.Outdated => F("checkProgram.version.outdated", Short(_run!.Commit), Short(_checks.Head)),
        _ => null,
    };

    /// <summary>ChecksProgramText once the program is open: the line keeps its room while it opens.</summary>
    public string OpenedText => T("checkProgram.running");

    /// <summary>ChecksProgramVersion once the program is open; null before the first run.</summary>
    public string? OpenedVersionText => _run is { } run ? F("checkProgram.version.running", Short(run.Commit), Clock) : null;

    /// <summary>ChecksProgramLastLine; null when the state shows none.</summary>
    public string? LastLine => State switch
    {
        CheckProgramState.Opening => LastWritten,
        CheckProgramState.Failed when _run?.Error is not null => null,
        CheckProgramState.Failed or CheckProgramState.Crashed => LastWritten ?? T("failure.none"),
        _ => null,
    };

    /// <summary>ChecksProgramOutput; null when the state shows none, or nothing was written.</summary>
    public string? Output => State is CheckProgramState.Opening or CheckProgramState.Failed or CheckProgramState.Crashed
        && FailureOutputViewModel.OutputOf(_run?.Look?.Output) is { } output
            ? State == CheckProgramState.Failed ? $"$ {_run!.Command}\n{output}" : output
            : null;

    public bool CanOpen => State is CheckProgramState.Ready or CheckProgramState.Done;

    /// <summary>取消 while it opens, 不重開了 while it does not close.</summary>
    public bool CanCancel => State is CheckProgramState.Opening or CheckProgramState.NotClosing or CheckProgramState.WindowGone;

    /// <summary>切到程式 beside another button that matters more, or as much; not without a window (window-gone decision).</summary>
    public bool CanSwitch => State is CheckProgramState.Running or CheckProgramState.Outdated && HasWindow;

    /// <summary>重試 or 重新開啟, and the output can be copied.</summary>
    public bool HasFailed => State is CheckProgramState.Failed or CheckProgramState.Crashed;

    public string OpenText => T("checkProgram.open");

    public string CancelText => T(State == CheckProgramState.Opening ? "manualCheck.cancel" : "checkProgram.keep");

    public string SwitchText => T("checkProgram.switch");

    public string ReopenText => T("checkProgram.reopen");

    public string EndText => T("checkProgram.end");

    /// <summary>What the same command is called when HEAD has moved.</summary>
    public string OpenNewText => T("checkProgram.reopenNew");

    public string RetryText => T(State == CheckProgramState.Crashed ? "checkProgram.openAgain" : "manualCheck.retry");

    public string CopyLabel => T("chat.copy.error");

    /// <summary>顯示更多輸出 or 收合.</summary>
    public string ToggleText => T(IsOutputOpen ? "chat.me.collapse" : "failure.more");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleText))]
    private bool _isOutputOpen;

    /// <summary>已複製錯誤輸出, or that Windows refused it; null before a copy.</summary>
    [ObservableProperty]
    private string? _copyText;

    private bool HasWindow => _run?.Look is { HasWindow: true };

    private DateTimeOffset Now => _desk.Time.GetUtcNow();

    private string Clock => WorkspacesViewModel.Local(_desk.Time, _run!.At).ToString("HH:mm", CultureInfo.InvariantCulture);

    private string ExitCode => (_run?.Look?.ExitCode ?? 0).ToString(CultureInfo.InvariantCulture);

    private string? LastWritten => FailureOutputViewModel.LastLineOf(_run?.Look?.Output);

    /// <summary>The checks changed: the command, HEAD, the phase or the cases.</summary>
    internal void Follow()
    {
        foreach (var property in Properties)
        {
            OnPropertyChanged(property);
        }
    }

    /// <summary>開啟程式, and what 開始驗收 does: runs the command unless it runs already (start-again decision).</summary>
    [RelayCommand]
    private void Open()
    {
        if (_timer is not null || !IsShown || _checks.Worktree is not { } worktree)
        {
            return;
        }

        var run = _run = new Run(Command!, _checks.Head, Now);
        IsOutputOpen = false;
        CopyText = null;
        try
        {
            run.Process = _desk.Programs!.Start(run.Command, worktree);
            _timer = _desk.Time.CreateTimer(_ => _desk.OnContext(Look), null, LookTime, LookTime);
        }
        catch (IOException ex)
        {
            run.Error = ex.Message;
            _ended = CheckProgramState.Failed;
        }

        Follow();
    }

    /// <summary>取消 stops the command and what it started; 不重開了 leaves the program as it is.</summary>
    [RelayCommand]
    private void Cancel()
    {
        switch (State)
        {
            case CheckProgramState.Opening:
                _run!.Process!.Stop();
                End(CheckProgramState.Ready);
                break;
            case CheckProgramState.NotClosing or CheckProgramState.WindowGone:
                _run!.AskedAt = null;
                Follow();
                break;
        }
    }

    [RelayCommand]
    private void Switch()
    {
        if (_timer is not null)
        {
            _run!.Process!.Show();
        }
    }

    /// <summary>Asks the program to close; the next look that finds it gone opens it again.</summary>
    [RelayCommand]
    private void Reopen()
    {
        if (State is CheckProgramState.Running or CheckProgramState.Outdated && _run!.AskedAt is null)
        {
            _run.AskedAt = Now;
            _run.Process!.AskToClose();
        }
    }

    /// <summary>結束並重開: ends the program that has no window left to close; the look that finds it gone opens it again (window-gone decision).</summary>
    [RelayCommand]
    private void EndAndReopen()
    {
        if (State == CheckProgramState.WindowGone)
        {
            _run!.IsStopped = true;
            _run.Process!.Stop();
        }
    }

    [RelayCommand]
    private void Retry() => Open();

    [RelayCommand]
    private void ToggleOutput() => IsOutputOpen = !IsOutputOpen;

    [RelayCommand]
    private void Copy()
    {
        if (Output is { } output)
        {
            CopyText = T(_desk.Clipboard.TrySetText(output) ? "chat.copied.error" : "clipboard.failed");
        }
    }

    private void Look()
    {
        // A tick that was on its way when the run ended.
        if (_timer is null || _run is not { } run)
        {
            return;
        }

        var before = run.Shown;
        var look = run.Look = run.Process!.Look();
        run.ShownAt ??= look.HasWindow ? Now : null;
        run.IsDetached |= look is { ExitCode: not null, HasWindow: true };
        run.WindowlessSince = look is { ExitCode: not null, HasWindow: false } ? run.WindowlessSince ?? Now : null;
        if (run.WindowlessSince is { } since && look.ExitCode is { } code)
        {
            var hasFailed = run.ShownAt is null && code != 0;
            var reopens = run.AskedAt is not null;
            // A command that waits for its program ends with it, and what is left is a build server. One that did not wait says
            // nothing about a program without a window: opened now, it would run twice. A program that was ended may still hold its files.
            var isOver = reopens ? !run.IsDetached && !run.IsStopped : hasFailed || Now - since >= LingerTime;
            if (isOver || !look.HasProcesses)
            {
                End(reopens ? CheckProgramState.Ready
                    : hasFailed ? CheckProgramState.Failed
                    : run.ShownAt is null ? CheckProgramState.Done
                    : code != 0 ? CheckProgramState.Crashed
                    : CheckProgramState.Ready);
                if (reopens)
                {
                    Open();
                }

                return;
            }
        }

        // Most looks at an open program find nothing new.
        run.Shown = (Buttons, TimeText, look.Output);
        if (run.Shown != before)
        {
            Follow();
        }
    }

    private void End(CheckProgramState state)
    {
        _timer?.Dispose();
        _timer = null;
        _run!.Process!.Dispose();
        _run.EndedAt = Now;
        _ended = state;
        Follow();
    }

    // How long the program was open.
    private string OpenTime()
    {
        var time = _run!.EndedAt - _run.ShownAt ?? TimeSpan.Zero;
        return time.TotalMinutes < 1 ? F("checkProgram.seconds", (int)time.TotalSeconds)
            : time.TotalHours < 1 ? F("stage.minutes", (int)time.TotalMinutes)
            : F("stage.hours", (int)time.TotalHours, time.Minutes);
    }

    private static string Short(string? commit) => commit is null ? "?" : ManualCheckCardViewModel.Short(commit);

    private string T(string key) => _desk.Localizer.Get(key);

    private string F(string key, params object[] arguments) => _desk.Localizer.Format(key, arguments);

    // One run of the command, opened at the version Commit.
    private sealed class Run(string command, string? commit, DateTimeOffset at)
    {
        public string Command { get; } = command;

        public string? Commit { get; } = commit;

        public DateTimeOffset At { get; } = at;

        // Null when it could not be started; Error says why.
        public IProgramRun? Process { get; set; }

        public string? Error { get; set; }

        public ProgramLook? Look { get; set; }

        public DateTimeOffset? ShownAt { get; set; }

        // The command has ended and there is no window.
        public DateTimeOffset? WindowlessSince { get; set; }

        // The command has ended while the window was there: it did not wait for its program.
        public bool IsDetached { get; set; }

        // 結束並重開 was pressed.
        public bool IsStopped { get; set; }

        // 關閉並重開 was pressed.
        public DateTimeOffset? AskedAt { get; set; }

        public DateTimeOffset? EndedAt { get; set; }

        // What the last look showed on the line.
        public (object Buttons, string? Time, string Output)? Shown { get; set; }
    }
}
