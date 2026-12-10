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
        _ = (cloner, hostKeys, settings, recent, files, picker, clipboard, terminal, localizer, userProfile);
        throw new NotImplementedException();
    }

    public event EventHandler? BackRequested;

    public event EventHandler<ClonedFolder>? Cloned;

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

    /// <summary>The fields can be edited only on the form (no panel shown).</summary>
    public bool IsFormEnabled => State == CloneState.Form;

    public bool IsRunning => State is CloneState.Connecting or CloneState.Receiving or CloneState.CheckingOut;

    /// <summary>True when the address parses, the parent is not empty, the name is usable and the destination is free.</summary>
    public bool CanClone => throw new NotImplementedException();

    [RelayCommand(CanExecute = nameof(CanClone))]
    private Task CloneAsync() => throw new NotImplementedException();

    /// <summary>"取消 clone".</summary>
    [RelayCommand]
    private void Stop() => throw new NotImplementedException();

    [RelayCommand(CanExecute = nameof(CanTrust))]
    private Task TrustAsync() => throw new NotImplementedException();

    private bool CanTrust() => State == CloneState.HostKey;

    [RelayCommand]
    private void HostKeyCancel() => throw new NotImplementedException();

    [RelayCommand]
    private void CopyTest() => throw new NotImplementedException();

    [RelayCommand]
    private void OpenTerminalTest() => throw new NotImplementedException();

    [RelayCommand]
    private void UseHttps() => throw new NotImplementedException();

    [RelayCommand]
    private Task RetryAsync() => throw new NotImplementedException();

    [RelayCommand]
    private void Browse() => throw new NotImplementedException();

    [RelayCommand]
    private void Back() => throw new NotImplementedException();

    // Keeps the analyzers quiet about the stub's unused events until the real body raises them.
    internal void Raise(ClonedFolder cloned)
    {
        BackRequested?.Invoke(this, EventArgs.Empty);
        Cloned?.Invoke(this, cloned);
    }
}
