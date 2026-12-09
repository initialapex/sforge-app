// Target stubs: the parameters and events are used once the members are implemented; remove this line then.
#pragma warning disable CS9113, CS0067
using System.Collections.ObjectModel;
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
    public event EventHandler? EnterRequested;

    public event EventHandler? BackRequested;

    public string Folder { get; } = folder;

    /// <summary>The folder's name, shown as the page title and in the Enter button.</summary>
    public string Name => throw new NotImplementedException();

    public ObservableCollection<CheckRowViewModel> MachineRows { get; } = [];

    public ObservableCollection<CheckRowViewModel> RepoRows { get; } = [];

    /// <summary>The last report; null before the first check ends or when the CLI itself failed.</summary>
    public DoctorReport? Report { get; private set; }

    /// <summary>True when the last report has every item ok.</summary>
    public bool AllOk => throw new NotImplementedException();

    /// <summary>The number of items that are not ok and not red, for the top bar.</summary>
    public int NeedCount => throw new NotImplementedException();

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
    public string EnterText => throw new NotImplementedException();

    /// <summary>Runs doctor and rebuilds the rows.</summary>
    public Task CheckAsync() => throw new NotImplementedException();

    /// <summary>The window became active again: check again if a terminal fix was opened since the last check.</summary>
    public Task OnWindowActivatedAsync() => throw new NotImplementedException();

    [RelayCommand]
    private Task RecheckAsync() => throw new NotImplementedException();

    [RelayCommand(CanExecute = nameof(CanEnter))]
    private void Enter() => throw new NotImplementedException();

    [RelayCommand]
    private void Back() => throw new NotImplementedException();

    [RelayCommand]
    private Task ConfirmOkAsync() => throw new NotImplementedException();

    [RelayCommand]
    private void ConfirmCancel() => throw new NotImplementedException();
}

/// <summary>One item of the check: what it is, its state, why it matters, and how to fix it.</summary>
public partial class CheckRowViewModel : ObservableObject
{
    public CheckRowViewModel(string id, string title)
    {
        Id = id;
        Title = title;
    }

    public string Id { get; }

    public string Title { get; }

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

    public string TerminalAutomationId => "CheckTerminal_" + Id;

    public string CommandsAutomationId => "CheckCommands_" + Id;

    public string OutputAutomationId => "CheckOutput_" + Id;
}
