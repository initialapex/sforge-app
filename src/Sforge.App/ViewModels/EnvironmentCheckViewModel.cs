using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The environment check of one folder (APP-18): this computer and this repository as <c>sforge doctor</c> reports
/// them, the fixes the app runs, the ones handed to a terminal, and the way into the app (enter-rule decision:
/// allowed when no item is red).
/// </summary>
public partial class EnvironmentCheckViewModel(
    string folder,
    ISforgeService sforge,
    ICommandRunner commands,
    ITerminalLauncher terminal,
    IClipboardService clipboard,
    Localizer localizer) : ObservableObject
{
    // The online marketplace commands for install-plugin, until the CLI gives them (fix-run decision).
    private static readonly IReadOnlyList<string> MarketplaceCommands =
        ["claude plugin marketplace add initialapex/sforge", "claude plugin install sforge@sforge"];

    // The last fix run per item id, kept across the re-check so its output shows under the row.
    private readonly Dictionary<string, CommandOutcome> _runs = new(StringComparer.Ordinal);

    private (CheckRowViewModel Row, DoctorFix Fix)? _pending;
    private string? _exePath;
    private bool _terminalOpened;

    public event EventHandler? EnterRequested;

    public event EventHandler? BackRequested;

    public string Folder { get; } = folder;

    /// <summary>
    /// The detail of an ok git-repo row in place of doctor's, set when the folder was just cloned (after-clone
    /// decision): "剛 clone · 目前分支 &lt;branch&gt;（remote 的預設分支）· origin = &lt;host/path&gt;".
    /// </summary>
    public string? GitRepoNote { get; set; }

    /// <summary>The folder's name, shown as the page title and in the Enter button.</summary>
    public string Name =>
        Path.GetFileName(Folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) is { Length: > 0 } name ? name : Folder;

    /// <summary>Where Back goes: ‹ 換資料夾, or ‹ 回工作區 for a repository of the open group (repo-switch).</summary>
    public string BackText { get; set; } = localizer.Get("check.back");

    public string MachineTitle { get; } = localizer.Get("check.machine");

    public string MachineNote { get; } = localizer.Get("check.machineNote");

    public string RepoTitle { get; } = localizer.Get("check.repo");

    public string CheckingText { get; } = localizer.Get("check.checking");

    public string RecheckText { get; } = localizer.Get("check.recheck");

    public string CancelText { get; } = localizer.Get("check.cancel");

    public ObservableCollection<CheckRowViewModel> MachineRows { get; } = [];

    public ObservableCollection<CheckRowViewModel> RepoRows { get; } = [];

    /// <summary>
    /// The sforge.exe the last check ran; the workspace list runs the same one (exe-for-the-list decision). Before a check has
    /// ended, the one that was found for the folder already.
    /// </summary>
    public string? ExePath => _exePath ?? sforge.KnownExe(Folder);

    /// <summary>The last report; null before the first check ends or when the CLI itself failed.</summary>
    public DoctorReport? Report { get; private set; }

    /// <summary>True when the last report has every item ok.</summary>
    public bool AllOk => Report is not null && Report.Items.All(i => i.Status == DoctorStatus.Ok);

    /// <summary>The number of items that are not ok and not red.</summary>
    public int NeedCount => Report?.Items.Count(i => i.Status is not DoctorStatus.Ok and not DoctorStatus.Block) ?? 0;

    /// <summary>What the top bar counts: every item that is not ok; without a report, the CLI that gave none.</summary>
    public int OpenCount => Report?.Items.Count(i => i.Status != DoctorStatus.Ok) ?? 1;

    [ObservableProperty]
    private bool _isChecking;

    /// <summary>Warning-red text when the CLI could not give a report (not found, too old, failed).</summary>
    [ObservableProperty]
    private string? _cliError;

    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    private bool _summaryIsWarning;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EnterCommand))]
    private bool _canEnter;

    /// <summary>The question shown before a fix runs (setup explanation or the CLI's confirm text); null when none.</summary>
    [ObservableProperty]
    private string? _confirmText;

    [ObservableProperty]
    private string _confirmOkText = string.Empty;

    /// <summary>The text of the Enter button: "進入 &lt;name&gt;".</summary>
    public string EnterText => localizer.Format("check.enter", Name);

    /// <summary>Runs doctor and rebuilds the rows.</summary>
    public async Task CheckAsync()
    {
        _terminalOpened = false;
        _pending = null;
        ConfirmText = null;
        IsChecking = true;
        Summary = CheckingText;
        SummaryIsWarning = false;
        CheckOutcome outcome;
        try
        {
            outcome = await sforge.CheckAsync(Folder).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            outcome = new CheckOutcome(null, CheckProblem.CliFailed, null, [], ex.Message);
        }

        Apply(outcome);
        IsChecking = false;
    }

    /// <summary>The window became active again: check again if a terminal fix was opened since the last check.</summary>
    public Task OnWindowActivatedAsync() => _terminalOpened && !IsChecking ? CheckAsync() : Task.CompletedTask;

    [RelayCommand]
    private Task RecheckAsync() => CheckAsync();

    [RelayCommand(CanExecute = nameof(CanEnter))]
    private void Enter() => EnterRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private async Task ConfirmOkAsync()
    {
        var pending = _pending;
        _pending = null;
        ConfirmText = null;
        if (pending is { } fix)
        {
            await RunFixAsync(fix.Row, fix.Fix).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private void ConfirmCancel()
    {
        _pending = null;
        ConfirmText = null;
    }

    private void Apply(CheckOutcome outcome)
    {
        Report = outcome.Report;
        _exePath = outcome.ExePath;
        MachineRows.Clear();
        RepoRows.Clear();
        if (outcome.Report is not { } report)
        {
            CliError = DoctorTexts.CliError(localizer, outcome);
            Summary = string.Empty;
            CanEnter = false;
        }
        else
        {
            CliError = null;
            Rebuild(report, outcome.ExeVersion);
            var blocks = report.Items.Count(i => i.Status == DoctorStatus.Block);
            Summary = blocks > 0 ? localizer.Format("check.summaryBlock", blocks)
                : OpenCount > 0 ? localizer.Format("check.summaryNeed", OpenCount)
                : localizer.Get("check.summaryOk");
            SummaryIsWarning = blocks > 0;
            CanEnter = blocks == 0;
        }

        OnPropertyChanged(nameof(Report));
        OnPropertyChanged(nameof(AllOk));
        OnPropertyChanged(nameof(NeedCount));
    }

    private void Rebuild(DoctorReport report, string? exeVersion)
    {
        // The first row (doctor order) with a given app fix gets the button; later rows with the same commands point to it.
        var firstByCommands = new Dictionary<string, CheckRowViewModel>(StringComparer.Ordinal);
        foreach (var item in report.Items)
        {
            var row = new CheckRowViewModel(item.Id, DoctorTexts.Title(localizer, item), localizer)
            {
                Status = item.Status,
                StatusText = DoctorTexts.Status(localizer, item.Status),
                Detail = item is { Id: "git-repo", Status: DoctorStatus.Ok } && GitRepoNote is { } note
                    ? note
                    : DoctorTexts.Detail(localizer, item, report, ExePath, exeVersion),
                Why = DoctorTexts.Why(localizer, item),
            };
            AttachFix(row, item, firstByCommands);
            if (_runs.TryGetValue(item.Id, out var run))
            {
                row.Output = OutputText(run, item.Status);
                if (row.Output is null)
                {
                    _runs.Remove(item.Id);
                }
            }

            (item.Group == DoctorGroup.Machine ? MachineRows : RepoRows).Add(row);
        }
    }

    private void AttachFix(CheckRowViewModel row, DoctorItem item, Dictionary<string, CheckRowViewModel> firstByCommands)
    {
        if (item.Fix is not { } fix)
        {
            return;
        }

        if (fix.Kind == DoctorFixKind.App && fix.Commands.Count > 0)
        {
            var key = string.Join('\n', fix.Commands);
            if (firstByCommands.TryGetValue(key, out var first))
            {
                row.SharedHint = localizer.Format("check.shared", first.Title);
                return;
            }

            firstByCommands[key] = row;
            var (label, confirm, okText) = AppFixTexts(item, fix);
            row.FixLabel = label;
            row.FixCommand = new AsyncRelayCommand(() => RequestFixAsync(row, fix, confirm, okText));
            return;
        }

        var terminalCommands = fix.Kind == DoctorFixKind.App && fix.Action == "install-plugin" && fix.Commands.Count == 0
            ? MarketplaceCommands
            : fix.Commands;
        if (terminalCommands.Count == 0)
        {
            row.Guidance = item.Id == "host-login" ? localizer.Get("fix.platform") : fix.Label;
            return;
        }

        var text = string.Join(Environment.NewLine, terminalCommands);
        row.TerminalCommands = text;
        row.CopyCommand = new RelayCommand(() =>
        {
            var isCopied = clipboard.TrySetText(text);
            row.CopyMessage = localizer.Get(isCopied ? "check.copied" : "clipboard.failed");
        });
        row.OpenTerminalCommand = new RelayCommand(() =>
        {
            terminal.Open(terminalCommands, fix.Cwd ?? Folder);
            row.IsWaitingForTerminal = true;
            _terminalOpened = true;
        });
    }

    // The button label, the question asked before the run (null: runs at once), and the question's OK text.
    private (string Label, string? Confirm, string OkText) AppFixTexts(DoctorItem item, DoctorFix fix)
    {
        var confirmOk = localizer.Get("check.confirm");
        return fix.Action switch
        {
            "setup" when item.Status == DoctorStatus.Block =>
                (localizer.Get("fix.setup.enable"), localizer.Get("check.setupExplain"), localizer.Get("check.confirmSetup")),
            "setup" when fix.Confirm is not null =>
                (localizer.Get("fix.setup.replace"), localizer.Format("check.replaceHooks", DoctorTexts.Fact(item, "hooksPath") ?? string.Empty), localizer.Get("check.confirmReplace")),
            "setup" => (localizer.Get("fix.setup.machine"), null, confirmOk),
            "install-cli" or "enable-plugin" => (localizer.Get("fix." + fix.Action), fix.Confirm, confirmOk),
            "open-setup-pr" => (DoctorTexts.Text(localizer, "fix.open-setup-pr." + DoctorTexts.Fact(item, "platform")) ?? fix.Label, fix.Confirm, confirmOk),
            _ => (fix.Label, fix.Confirm, confirmOk),
        };
    }

    private Task RequestFixAsync(CheckRowViewModel row, DoctorFix fix, string? confirm, string okText)
    {
        if (confirm is null)
        {
            return RunFixAsync(row, fix);
        }

        _pending = (row, fix);
        ConfirmOkText = okText;
        ConfirmText = confirm;
        return Task.CompletedTask;
    }

    private async Task RunFixAsync(CheckRowViewModel row, DoctorFix fix)
    {
        row.IsBusy = true;
        CommandOutcome outcome;
        try
        {
            outcome = await commands.RunAsync(fix.Commands, fix.Cwd).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            outcome = new CommandOutcome(false, ex.Message);
        }
        finally
        {
            row.IsBusy = false;
        }

        _runs[row.Id] = outcome;
        await CheckAsync().ConfigureAwait(true);
    }

    // A failed run always shows its output; a run that worked shows it only while its item is still not ok.
    private string? OutputText(CommandOutcome run, string status)
    {
        if (!run.Success)
        {
            return localizer.Get("check.failed") + Environment.NewLine + run.Output.Trim();
        }

        return status == DoctorStatus.Ok ? null : localizer.Get("check.output") + Environment.NewLine + run.Output.Trim();
    }
}

/// <summary>One item of the check: what it is, its state, why it matters, and how to fix it.</summary>
public partial class CheckRowViewModel : ObservableObject
{
    public CheckRowViewModel(string id, string title, Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        Id = id;
        Title = title;
        CopyText = localizer.Get("check.copy");
        OpenTerminalText = localizer.Get("check.openTerminal");
        InTerminalText = localizer.Get("check.inTerminal");
        BusyText = localizer.Get("check.busy");
    }

    public string Id { get; }

    public string Title { get; }

    public string CopyText { get; }

    public string OpenTerminalText { get; }

    public string InTerminalText { get; }

    public string BusyText { get; }

    /// <summary>The doctor status: ok, need, block, or wait.</summary>
    [ObservableProperty]
    private string _status = DoctorStatus.Wait;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string _detail = string.Empty;

    /// <summary>The reason; null when the item is ok.</summary>
    [ObservableProperty]
    private string? _why;

    /// <summary>The label of the app-fix button; null when this row shows no button.</summary>
    [ObservableProperty]
    private string? _fixLabel;

    /// <summary>"和「title」一起處理" when another row's button runs the same fix; otherwise null.</summary>
    [ObservableProperty]
    private string? _sharedHint;

    /// <summary>The commands of a terminal fix, one per line; null for other rows.</summary>
    [ObservableProperty]
    private string? _terminalCommands;

    /// <summary>The result of the last click on the copy button (copied, or refused); null before the first one.</summary>
    [ObservableProperty]
    private string? _copyMessage;

    /// <summary>What to do by hand when a terminal fix has no commands (for example setting the platform); null otherwise.</summary>
    [ObservableProperty]
    private string? _guidance;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isWaitingForTerminal;

    /// <summary>The output of a fix that failed or left the item not ok, with its label; null otherwise.</summary>
    [ObservableProperty]
    private string? _output;

    public IAsyncRelayCommand? FixCommand { get; set; }

    public IRelayCommand? CopyCommand { get; set; }

    public IRelayCommand? OpenTerminalCommand { get; set; }

    public string AutomationId => "Check_" + Id;

    public string StatusAutomationId => "CheckStatus_" + Id;

    public string DetailAutomationId => "CheckDetail_" + Id;

    public string WhyAutomationId => "CheckWhy_" + Id;

    public string FixAutomationId => "CheckFix_" + Id;

    public string CopyAutomationId => "CheckCopy_" + Id;

    public string CopyMessageAutomationId => "CheckCopyMessage_" + Id;

    public string TerminalAutomationId => "CheckTerminal_" + Id;

    public string CommandsAutomationId => "CheckCommands_" + Id;

    public string OutputAutomationId => "CheckOutput_" + Id;
}
