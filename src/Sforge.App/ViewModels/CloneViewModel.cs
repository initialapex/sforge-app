using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Clone;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>What the clone page shows below the form.</summary>
public enum CloneState
{
    /// <summary>The form can be edited; no panel.</summary>
    Form,
    Connecting,
    Receiving,
    CheckingOut,

    /// <summary>First connection to an SSH host: the fingerprint to compare and "trust".</summary>
    HostKey,

    /// <summary>The host's key differs from known_hosts: warning red, no trust (host-key-changed decision).</summary>
    HostChanged,

    /// <summary>The SSH login was refused: the <c>ssh -T</c> test and the switch to HTTPS.</summary>
    AuthFailed,

    /// <summary>Any other failure: git's last output lines in warning red.</summary>
    Failed,
}

/// <summary>A successful clone: the new folder, its checked-out branch and the address it came from.</summary>
public sealed record ClonedFolder(string Folder, string? Branch, GitRemoteAddress Address);

/// <summary>
/// The clone page of the start screen (APP-18, screen A2): the address, the parent folder and the folder name, the
/// clone with its progress and cancel, the SSH host-key and login panels, then <see cref="Cloned"/>.
/// </summary>
public partial class CloneViewModel : ObservableObject
{
    // The lines of git's output shown under "clone 沒有成功：".
    private const int OutputLines = 6;

    private readonly IGitCloner _cloner;
    private readonly ISshHostKeys _hostKeys;
    private readonly CloneSettings _settings;
    private readonly RecentFolders _recent;
    private readonly IFileSystem _files;
    private readonly IFolderPicker _picker;
    private readonly IClipboardService _clipboard;
    private readonly ITerminalLauncher _terminal;
    private readonly Localizer _localizer;

    // Progress arrives on git's reader thread; it is shown on the thread that created the page.
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;

    private GitRemoteAddress? _address;
    private string? _destination;
    private bool _formValid;
    private bool _nameEdited;
    private bool _settingName;
    private bool _left;
    private HostKey? _hostKey;
    private CancellationTokenSource? _cancel;

    // The clone whose progress may still be shown; reports of an ended clone are dropped.
    private object? _run;

    public CloneViewModel(
        IGitCloner cloner,
        ISshHostKeys hostKeys,
        CloneSettings settings,
        RecentFolders recent,
        IFileSystem files,
        IFolderPicker picker,
        IClipboardService clipboard,
        ITerminalLauncher terminal,
        Localizer localizer,
        string userProfile)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _cloner = cloner;
        _hostKeys = hostKeys;
        _settings = settings;
        _recent = recent;
        _files = files;
        _picker = picker;
        _clipboard = clipboard;
        _terminal = terminal;
        _localizer = localizer;
        Parent = settings.LoadLastParent() ?? Path.Combine(userProfile, "source", "repos");
        Update();
    }

    public event EventHandler? BackRequested;

    public event EventHandler<ClonedFolder>? Cloned;

    public string TitleText => _localizer.Get("clone.title");

    public string LeadText => _localizer.Get("clone.lead");

    public string BackText => _localizer.Get("clone.back");

    public string UrlLabel => _localizer.Get("clone.urlLabel");

    public string ParentLabel => _localizer.Get("clone.parentLabel");

    public string ParentHint => _localizer.Get("clone.parentHint");

    public string NameLabel => _localizer.Get("clone.nameLabel");

    public string BrowseText => _localizer.Get("clone.browse");

    public string GoText => _localizer.Get("clone.go");

    public string CancelText => _localizer.Get("clone.cancel");

    public string StopText => _localizer.Get("clone.stop");

    public string TrustText => _localizer.Get("clone.trust");

    public string UseHttpsText => _localizer.Get("clone.useHttps");

    public string RetryText => _localizer.Get("clone.retry");

    public string CopyText => _localizer.Get("clone.copy");

    public string OpenTerminalText => _localizer.Get("clone.openTerminal");

    [ObservableProperty]
    private string _url = string.Empty;

    [ObservableProperty]
    private string _parent = string.Empty;

    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>The parse result under the address: a hint, "SSH · host · path", or a warning-red error.</summary>
    [ObservableProperty]
    private string _urlInfo = string.Empty;

    [ObservableProperty]
    private bool _urlInfoIsError;

    /// <summary>"會 clone 到 &lt;folder&gt;", or why the name or the folder cannot be used (warning red).</summary>
    [ObservableProperty]
    private string _destinationText = string.Empty;

    [ObservableProperty]
    private bool _destinationIsError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFormEnabled), nameof(IsRunning), nameof(CanClone), nameof(IsProgressIndeterminate))]
    [NotifyPropertyChangedFor(nameof(ShowsHostKey), nameof(ShowsHostChanged), nameof(ShowsAuth), nameof(ShowsError))]
    [NotifyCanExecuteChangedFor(nameof(CloneCommand), nameof(TrustCommand))]
    private CloneState _state;

    /// <summary>The panel's first line: "連線 &lt;host&gt;…", "下載中 45%", "下載完成".</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private double _progressPercent;

    /// <summary>"Receiving objects 134/297" while receiving, "取出檔案…" while checking out.</summary>
    [ObservableProperty]
    private string _progressDetail = string.Empty;

    /// <summary>"第一次連 &lt;host&gt;" or, for a changed key, its warning title.</summary>
    [ObservableProperty]
    private string _hostKeyTitle = string.Empty;

    [ObservableProperty]
    private string _hostKeyText = string.Empty;

    [ObservableProperty]
    private string _fingerprint = string.Empty;

    [ObservableProperty]
    private string _keyType = string.Empty;

    /// <summary>The key type in parentheses, shown after the fingerprint: "（ED25519）".</summary>
    [ObservableProperty]
    private string _keyTypeText = string.Empty;

    [ObservableProperty]
    private string _authTitle = string.Empty;

    [ObservableProperty]
    private string _authText = string.Empty;

    /// <summary>The <c>ssh -T</c> command with the same ssh that git uses.</summary>
    [ObservableProperty]
    private string _sshTestCommand = string.Empty;

    /// <summary>"clone 沒有成功：" and git's last output lines.</summary>
    [ObservableProperty]
    private string _errorText = string.Empty;

    /// <summary>The line under the buttons in place of the prototype's toasts (inline-messages decision).</summary>
    [ObservableProperty]
    private string? _message;

    /// <summary>
    /// The fields can be edited on the form and after a failure that has no panel of its own (editing it returns to
    /// the form); not while git runs, and not while a host-key or login panel waits for an answer.
    /// </summary>
    public bool IsFormEnabled => State is CloneState.Form or CloneState.Failed;

    /// <summary>The address parses: its info line reads as a confirmation rather than a hint.</summary>
    public bool IsUrlParsed => _address is not null;

    public bool IsRunning => State is CloneState.Connecting or CloneState.Receiving or CloneState.CheckingOut;

    /// <summary>The bar is a spinner until objects arrive and while files are checked out.</summary>
    public bool IsProgressIndeterminate => State != CloneState.Receiving;

    public bool ShowsHostKey => State == CloneState.HostKey;

    public bool ShowsHostChanged => State == CloneState.HostChanged;

    public bool ShowsAuth => State == CloneState.AuthFailed;

    public bool ShowsError => State == CloneState.Failed;

    /// <summary>True when the address parses, the parent is not empty, the name is usable and the destination is free.</summary>
    public bool CanClone => IsFormEnabled && _formValid;

    [RelayCommand(CanExecute = nameof(CanClone))]
    private Task CloneAsync() => RunCloneAsync();

    /// <summary>"取消 clone".</summary>
    [RelayCommand]
    private void Stop() => _cancel?.Cancel();

    [RelayCommand(CanExecute = nameof(CanTrust))]
    private async Task TrustAsync()
    {
        if (_address is not { } address || _hostKey is not { } key)
        {
            return;
        }

        try
        {
            await _hostKeys.TrustAsync(address, key).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowFailure(ex.Message, null);
            return;
        }

        await RunCloneAsync().ConfigureAwait(true);
    }

    private bool CanTrust() => State == CloneState.HostKey;

    [RelayCommand]
    private void HostKeyCancel()
    {
        _hostKey = null;
        State = CloneState.Form;
    }

    [RelayCommand]
    private void CopyTest()
    {
        var isCopied = _clipboard.TrySetText(SshTestCommand);
        Message = _localizer.Get(isCopied ? "clone.copied" : "clipboard.failed");
    }

    [RelayCommand]
    private void OpenTerminalTest() => _terminal.Open([SshTestCommand], null);

    [RelayCommand]
    private void UseHttps()
    {
        if (_address is { } address)
        {
            Url = address.ToHttpsUrl();
        }

        _hostKey = null;
        State = CloneState.Form;
        Message = _localizer.Get("clone.switchedHttps");
    }

    [RelayCommand]
    private Task RetryAsync() => RunCloneAsync();

    [RelayCommand]
    private void Browse()
    {
        if (_picker.PickFolder(_localizer.Get("clone.pickTitle")) is { Length: > 0 } folder)
        {
            Parent = folder;
        }
    }

    [RelayCommand]
    private void Back()
    {
        // Leaving stops a running clone: its folder is removed and no check opens behind the start screen.
        _left = true;
        _cancel?.Cancel();
        BackRequested?.Invoke(this, EventArgs.Empty);
    }

    partial void OnUrlChanged(string value)
    {
        _address = GitRemoteAddress.TryParse(value);

        // The name follows the repository until the developer edits it.
        if (!_nameEdited)
        {
            _settingName = true;
            try
            {
                Name = _address?.Name ?? string.Empty;
            }
            finally
            {
                _settingName = false;
            }
        }

        FormEdited();
    }

    partial void OnNameChanged(string value)
    {
        if (!_settingName)
        {
            _nameEdited = true;
        }

        FormEdited();
    }

    partial void OnParentChanged(string value) => FormEdited();

    private void FormEdited()
    {
        // An edit after a failure starts over: the stale error goes away.
        if (State == CloneState.Failed)
        {
            State = CloneState.Form;
        }

        Update();
    }

    // The texts under the fields and whether the form can be cloned (form-rules decision).
    private void Update()
    {
        UrlInfoIsError = false;
        if (string.IsNullOrWhiteSpace(Url))
        {
            UrlInfo = _localizer.Get("clone.urlHint");
        }
        else if (_address is { } address)
        {
            UrlInfo = _localizer.Format("clone.urlParsed", address.Kind == RemoteKind.Ssh ? "SSH" : "HTTPS", address.Host, address.Path);
        }
        else
        {
            UrlInfo = _localizer.Get("clone.urlError");
            UrlInfoIsError = true;
        }

        _destination = null;
        var (text, isError) = CloneForm.CheckName(Name) switch
        {
            CloneNameProblem.Empty => (_localizer.Get("clone.nameDefault"), false),
            CloneNameProblem.InvalidCharacter => (_localizer.Format("clone.nameInvalid", CloneForm.InvalidCharacters), true),
            CloneNameProblem.Reserved => (_localizer.Format("clone.nameReserved", Name), true),
            CloneNameProblem.TrailingDotOrSpace => (_localizer.Get("clone.nameTrailing"), true),
            _ => DestinationCheck(),
        };
        DestinationText = text;
        DestinationIsError = isError;
        _formValid = _address is not null && _destination is not null;
        OnPropertyChanged(nameof(IsUrlParsed));
        OnPropertyChanged(nameof(CanClone));
        CloneCommand.NotifyCanExecuteChanged();
    }

    private (string Text, bool IsError) DestinationCheck()
    {
        if (string.IsNullOrWhiteSpace(Parent))
        {
            return (string.Empty, false);
        }

        var destination = CloneForm.Destination(Parent.Trim(), Name);
        if (_files.FileExists(destination) || _files.DirectoryHasEntries(destination))
        {
            return (_localizer.Format("clone.exists", destination), true);
        }

        _destination = destination;
        return (_localizer.Format("clone.destination", destination), false);
    }

    private async Task RunCloneAsync()
    {
        if (_address is not { } address || _destination is not { } destination)
        {
            return;
        }

        Message = null;
        _hostKey = null;
        var run = new object();
        _run = run;
        ProgressPercent = 0;
        ProgressDetail = string.Empty;
        StatusText = _localizer.Format("clone.connecting", address.Host);
        State = CloneState.Connecting;

        CloneResult result;
        using (var cancel = new CancellationTokenSource())
        {
            _cancel = cancel;
            try
            {
                result = await _cloner.CloneAsync(address.Url, destination, new ProgressSink(this, run), cancel.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                result = new CloneResult(CloneFailure.Canceled, string.Empty, null);
            }
            catch (Exception ex)
            {
                result = new CloneResult(CloneFailure.Other, ex.Message, null);
            }
            finally
            {
                _cancel = null;
                _run = null;
            }
        }

        await ShowResultAsync(result, address, destination).ConfigureAwait(true);
    }

    private async Task ShowResultAsync(CloneResult result, GitRemoteAddress address, string destination)
    {
        switch (result.Failure)
        {
            case CloneFailure.None:
                Remember(destination);
                State = CloneState.Form;
                if (!_left)
                {
                    Cloned?.Invoke(this, new ClonedFolder(destination, result.Branch, address));
                }

                break;
            case CloneFailure.Canceled:
                State = CloneState.Form;
                Message = Leftover(destination) ?? _localizer.Get("clone.canceled");
                break;
            case CloneFailure.HostKeyUnknown or CloneFailure.HostKeyChanged:
                await ShowHostKeyAsync(result, address, destination).ConfigureAwait(true);
                break;
            case CloneFailure.AuthFailed:
                await ShowAuthAsync(address).ConfigureAwait(true);
                break;
            default:
                ShowFailure(result.Output, destination);
                break;
        }
    }

    // The folder joins the recent list right away, and its parent is the next clone's default (recent-on-clone).
    private void Remember(string destination)
    {
        try
        {
            _recent.Add(destination);
            _settings.SaveLastParent(Parent.Trim());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Both are conveniences; a data folder that cannot be written does not stop the clone.
        }
    }

    private async Task ShowHostKeyAsync(CloneResult result, GitRemoteAddress address, string destination)
    {
        HostKey? key;
        try
        {
            key = await _hostKeys.ScanAsync(address).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            key = null;
        }

        // Without a key to show (no ssh-keyscan beside the ssh, or the scan failed) git's own output explains it.
        if (key is null)
        {
            ShowFailure(result.Output, destination);
            return;
        }

        Fingerprint = key.Fingerprint;
        KeyType = key.Type;
        KeyTypeText = _localizer.Format("clone.keyType", key.Type);
        if (result.Failure == CloneFailure.HostKeyUnknown)
        {
            _hostKey = key;
            HostKeyTitle = _localizer.Format("clone.hostKeyTitle", address.Host);
            HostKeyText = _localizer.Get("clone.hostKeyText");
            State = CloneState.HostKey;
        }
        else
        {
            HostKeyTitle = _localizer.Format("clone.hostChangedTitle", address.Host);
            HostKeyText = _localizer.Format("clone.hostChangedText", address.Host);
            State = CloneState.HostChanged;
        }
    }

    private async Task ShowAuthAsync(GitRemoteAddress address)
    {
        SshProgram program;
        try
        {
            program = await _hostKeys.SshProgramAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            program = new SshProgram("ssh", "ssh");
        }

        SshTestCommand = SshHostKeys.TestCommand(program, address);
        AuthTitle = _localizer.Get("clone.authTitle");
        AuthText = _localizer.Format("clone.authText", address.Host);
        State = CloneState.AuthFailed;
    }

    private void ShowFailure(string output, string? destination)
    {
        var lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(OutputLines);
        ErrorText = _localizer.Get("clone.failed") + "\n" + string.Join("\n", lines);
        Message = destination is null ? null : Leftover(destination);
        State = CloneState.Failed;
    }

    // A folder the cleanup could not remove would block the next clone: name it.
    private string? Leftover(string destination) =>
        _files.DirectoryHasEntries(destination) ? _localizer.Format("clone.leftover", destination) : null;

    private void Post(Action action)
    {
        if (_context is null)
        {
            action();
        }
        else
        {
            _context.Post(_ => action(), null);
        }
    }

    private void ShowProgress(object run, CloneProgress progress)
    {
        if (!ReferenceEquals(run, _run) || !IsRunning)
        {
            return;
        }

        switch (progress.Phase)
        {
            case ClonePhase.Receiving:
                ProgressPercent = progress.Percent;
                StatusText = _localizer.Format("clone.receiving", progress.Percent);
                ProgressDetail = _localizer.Format("clone.receivingDetail", progress.Done, progress.Total);
                State = CloneState.Receiving;
                break;
            case ClonePhase.CheckingOut:
                ProgressPercent = 100;
                StatusText = _localizer.Get("clone.downloaded");
                ProgressDetail = _localizer.Get("clone.checkingOut");
                State = CloneState.CheckingOut;
                break;
        }
    }

    private sealed class ProgressSink(CloneViewModel owner, object run) : IProgress<CloneProgress>
    {
        public void Report(CloneProgress value) => owner.Post(() => owner.ShowProgress(run, value));
    }
}
