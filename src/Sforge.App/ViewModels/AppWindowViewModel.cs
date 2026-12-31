using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Issues;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Notes;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The main window: the start screen, the environment check of a folder, or the app (<see cref="Shell"/>) for the
/// opened repository with its top bar. Flow: start -> check -> app; all ok skips the check (APP-18). A repository group
/// takes the same way for each of its repositories; that part is in AppWindowViewModel.Groups.cs.
/// </summary>
public partial class AppWindowViewModel(
    MainViewModel shell,
    Func<StartViewModel> createStart,
    Func<string, EnvironmentCheckViewModel> createCheck,
    RecentFolders recent,
    IWorkspaceSource workspaces,
    AppOptions options,
    Localizer localizer,
    Func<CloneViewModel>? createClone = null,
    Func<string, RepoMenuViewModel>? createRepoMenu = null,
    IMergeSource? merges = null,
    IWorkspaceCloser? closer = null,
    IConversations? conversations = null,
    ForgeHub? hub = null,
    NotesViewModel? notes = null,
    QuickNoteSettingsFile? noteSettings = null,
    ITrayNotices? trayNotices = null,
    LanguageMenuViewModel? languageMenu = null,
    IAppRelauncher? relauncher = null,
    IWorkspaceAbandoner? abandoner = null,
    IArchiveReader? archive = null,
    ClaudeAvailability? claude = null,
    IIssueSource? issues = null,
    GroupServices? groups = null,
    INotificationService? notifications = null,
    ModelMenuViewModel? modelMenu = null,
    ICheckRecorder? checkRecorder = null,
    ManualCheckDesk? checkDesk = null,
    QuestionStatusViewModel? questionStatus = null,
    VersionViewModel? version = null) : ObservableObject
{
    // True from 結束 until 取消; the notice of the first hide, read once from the data folder.
    private bool _exiting;
    private bool? _stillRunningShown;
    private bool _notesHooked;

    /// <summary>True after 結束 (tray menu) until 取消: closing the window then ends the app instead of hiding it.</summary>
    public bool IsExiting => _exiting;

    /// <summary>The window must show (結束 asks while agents work).</summary>
    public event EventHandler? ShowRequested;

    /// <summary>
    /// The window was hidden to the tray by its close button: 復原 of a manual check is out of sight, so a pending 通過 is
    /// written (leave-scope decision), and the first time ever (per data folder) the tray says that
    /// sforge keeps running.
    /// </summary>
    public void OnWindowHidden()
    {
        _ = checkDesk?.LeaveAllAsync();
        if (noteSettings is null || trayNotices is null)
        {
            return;
        }

        _stillRunningShown ??= noteSettings.Load().StillRunningShown;
        if (_stillRunningShown.Value)
        {
            return;
        }

        _stillRunningShown = true;
        trayNotices.Show(localizer.Get("tray.stillRunning"));
        noteSettings.Save(noteSettings.Load() with { StillRunningShown = true });
    }

    /// <summary>
    /// 結束 of the tray menu: with no agent at work the app may end (<see cref="CloseConfirmed"/>); otherwise the window
    /// shows and asks (<see cref="CloseQuestion"/>).
    /// </summary>
    [RelayCommand]
    private void Exit()
    {
        _exiting = true;
        if (RequestClose())
        {
            _closeConfirmed = true;
            CloseConfirmed?.Invoke(this, EventArgs.Empty);
            return;
        }

        ShowRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The language button's menu on the title bar (every screen); null when not given.</summary>
    public LanguageMenuViewModel? LanguageMenu { get; } = languageMenu;

    /// <summary>The model button's menu on the title bar (in the app only, where agents start); null when not given.</summary>
    public ModelMenuViewModel? ModelMenu { get; } = modelMenu;

    /// <summary>The version of this app on the title bar (every screen); null when not given.</summary>
    public VersionViewModel? Version { get; } = version;

    /// <summary>What happened to an answer, for a screen reader; one voice for all screens, so it is in the window.</summary>
    public QuestionStatusViewModel? QuestionStatus { get; } = questionStatus;

    private readonly IAppRelauncher? _relauncher = relauncher;

    /// <summary>"app 啟動的 N 個 claude session 會停止…" while restart now asks; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRestartConfirming))]
    private string? _restartQuestion;

    /// <summary>True while the restart dialog is open.</summary>
    public bool IsRestartConfirming => RestartQuestion is not null;

    public string RestartTitleText => localizer.Get("restart.title");

    public string RestartTerminalText => localizer.Get("restart.terminal");

    public string RestartConfirmText => localizer.Get("restart.confirm");

    public string RestartCancelText => localizer.Get("restart.cancel");

    /// <summary>
    /// Restart now: at once when no app-started agent works or waits, otherwise asks first (<see cref="RestartQuestion"/>).
    /// </summary>
    public Task RequestRestartAsync()
    {
        var atWork = AgentsAtWork();
        if (atWork == 0)
        {
            Relaunch();
        }
        else
        {
            RestartQuestion = localizer.Format("restart.question", atWork);
        }

        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task ConfirmRestartAsync()
    {
        if (conversations is not null)
        {
            await conversations.StopAllTurnsAsync().ConfigureAwait(true);
        }

        RestartQuestion = null;
        Relaunch();
    }

    [RelayCommand]
    private void CancelRestart() => RestartQuestion = null;

    // The same repository after the restart (restart-target): the app's, the check's, or none on the start screen.
    private void Relaunch()
    {
        var folder = IsShellVisible || (_isInGroup && Page is GroupEditorViewModel)
            ? RepositoryPath
            : (Page as EnvironmentCheckViewModel)?.Folder;

        // Nothing is at work, or the developer has confirmed: the window's close must neither ask again nor hide it.
        _closeConfirmed = true;
        _exiting = true;
        _relauncher?.Relaunch(RestartArguments.For(options, folder, Group?.Id));
    }

    // The workspaces whose app-started session works or waits for the developer.
    private int AgentsAtWork() => hub is null ? 0 : AgentsAtWork(hub.State);

    /// <summary>"sforge" on the start screen and the check; "&lt;repository&gt; - sforge" in the app.</summary>
    public string WindowTitle => IsShellVisible
        ? localizer.Format("titleBar.windowTitle", RepositoryName ?? string.Empty, localizer.Get("app.title"))
        : localizer.Get("app.title");

    /// <summary>The menu of the repository button; null outside the app.</summary>
    [ObservableProperty]
    private RepoMenuViewModel? _repoMenu;

    // The check of the opened folder: the top bar's environment button shows it again without running doctor.
    private EnvironmentCheckViewModel? _check;

    public MainViewModel Shell { get; } = shell;

    /// <summary>
    /// Esc of the window: from the conversation of an agent back to the lead's (esc-anywhere decision). False when the
    /// workspaces page shows none, or while a dialog or the panel of a quiet agent is open.
    /// </summary>
    public bool LeaveAgent()
    {
        if (!IsShellVisible || IsClosing || IsRestartConfirming
            || Shell.WorkspacesPage is not { Stage.Quiet.IsOpen: not true, ChatSide.LeaveAgentCommand: { } leave }
            || !leave.CanExecute(null))
        {
            return false;
        }

        leave.Execute(null);
        return true;
    }

    /// <summary>
    /// The full-window page: a <see cref="StartViewModel"/>, a <see cref="CloneViewModel"/>, an
    /// <see cref="EnvironmentCheckViewModel"/>, a <see cref="GroupEditorViewModel"/> or the <see cref="NotesViewModel"/>;
    /// null shows the app.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShellVisible))]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    private object? _page;

    public bool IsShellVisible => Page is null;

    /// <summary>Names and tooltips of the title bar buttons, in Windows' own words.</summary>
    public string MinimizeText => localizer.Get("titleBar.minimize");

    public string MaximizeText => localizer.Get("titleBar.maximize");

    public string RestoreText => localizer.Get("titleBar.restore");

    public string CloseText => localizer.Get("titleBar.close");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    private string? _repositoryName;

    [ObservableProperty]
    private string? _repositoryPath;

    /// <summary>"環境正常", "環境：N 項要修" when items are left to fix, or "檢查中…" until the check has ended.</summary>
    [ObservableProperty]
    private string _environmentText = string.Empty;

    [ObservableProperty]
    private bool _environmentNeedsAttention;

    /// <summary>True while the check of the current repository runs: nobody knows yet whether something is left to fix.</summary>
    [ObservableProperty]
    private bool _isEnvironmentChecking;

    /// <summary>
    /// Called once after the window is shown: <c>--group</c> opens that group at <c>--repo</c>, <c>--repo</c> alone opens
    /// that folder, otherwise the start screen shows.
    /// </summary>
    public Task StartAsync()
    {
        // The Snackbar's "restart now" after a language change (locale-setting). Subscribed here, not in a field
        // initializer, which cannot reach this instance; StartAsync runs once, right after the window shows.
        if (LanguageMenu is not null)
        {
            LanguageMenu.RestartRequested += (_, _) => _ = RequestRestartAsync();
        }

        // A group deleted meanwhile leaves the repository it was open at (group-restart).
        return options.Group is { } id && groups?.Store.Load().FirstOrDefault(g => g.Id == id) is { } group ? OpenGroupAsync(group, options.Repo)
            : options.Repo is { } repo ? OpenFolderAsync(repo)
            : ShowStartAsync();
    }

    /// <summary>Checks the folder; all ok enters the app at once, anything else shows the check.</summary>
    public Task OpenFolderAsync(string folder) => OpenAsync(folder, null);

    /// <summary>Opens a folder the clone page has just cloned: its check shows "剛 clone" on the git-repo row.</summary>
    public Task OpenClonedAsync(ClonedFolder cloned)
    {
        ArgumentNullException.ThrowIfNull(cloned);
        var note = cloned.Branch is { } branch
            ? localizer.Format("clone.checkNote", branch, cloned.Address.Display)
            : localizer.Format("clone.checkNoteNoBranch", cloned.Address.Display);
        return OpenAsync(cloned.Folder, note);
    }

    private async Task OpenAsync(string folder, string? gitRepoNote)
    {
        // A repository opened on its own leaves the group; a check that still runs for the group is late.
        IsWorkOpen = false;
        CloseGroup();
        var opening = _opening;
        var check = createCheck(folder);
        check.GitRepoNote = gitRepoNote;
        check.EnterRequested += (_, _) => Enter(check);
        check.BackRequested += (_, _) => _ = ShowStartAsync();
        Page = check;
        await check.CheckAsync().ConfigureAwait(true);
        if (check.AllOk && opening == _opening)
        {
            Enter(check);
        }
    }

    /// <summary>
    /// The window became active again (the developer may come back from a terminal): the check runs again if a fix was
    /// opened, and in the app the workspace list refreshes.
    /// </summary>
    public async Task OnActivatedAsync()
    {
        var check = Page as EnvironmentCheckViewModel ?? (IsShellVisible ? _check : null);
        if (check is null)
        {
            return;
        }

        await check.OnWindowActivatedAsync().ConfigureAwait(true);
        if (IsShellVisible && check == _check)
        {
            ShowEnvironmentOf(check);
            await workspaces.RefreshAsync().ConfigureAwait(true);

            // A PR may have been merged while the developer was away (close-section).
            if (merges is not null)
            {
                await merges.CheckAsync().ConfigureAwait(true);
            }
        }
    }

    /// <summary>"還有 N 個 agent 正在工作" while the app asks before it closes (close-while-running); null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsClosing))]
    private string? _closeQuestion;

    /// <summary>True while the app asks before it closes.</summary>
    public bool IsClosing => CloseQuestion is not null;

    public string StopAndCloseText => localizer.Get("close.stop");

    public string CancelCloseText => localizer.Get("close.cancel");

    private bool _closeConfirmed;

    /// <summary>The app may end now: the View shuts it down.</summary>
    public event EventHandler? CloseConfirmed;

    /// <summary>The window is about to close: true lets it, false keeps it open and asks (<see cref="CloseQuestion"/>).</summary>
    public bool RequestClose()
    {
        var atWork = _closeConfirmed ? 0 : AgentsAtWork();
        CloseQuestion = atWork > 0 ? localizer.Format("close.question", atWork) : null;
        return atWork == 0;
    }

    // One per workspace whose agent works or waits, and one per such chat that has not opened a workspace, in every
    // repository: two of them may have a workspace of the same id.
    private static int AgentsAtWork(HubState state)
    {
        static bool IsAtWork(SessionActivity activity) => activity is SessionActivity.Working or SessionActivity.Waiting;
        var workspaces = state.Sessions
            .Where(s => s.WorkspaceId is not null)
            .GroupBy(s => ((s.Repository ?? state.RepositoryPath)?.ToUpperInvariant(), s.WorkspaceId))
            .Count(g => IsAtWork(WorkspaceSessions.ActivityOf(state, g.OrderBy(s => s.At).Last())));
        return workspaces + state.Sessions.Count(s => s.WorkspaceId is null && IsAtWork(WorkspaceSessions.ActivityOf(state, s)));
    }

    [RelayCommand]
    private async Task StopAndCloseAsync()
    {
        if (conversations is not null)
        {
            await conversations.StopAllTurnsAsync().ConfigureAwait(true);
        }

        // 取消 also counts while the turns end.
        if (CloseQuestion is not null)
        {
            _closeConfirmed = true;
            CloseConfirmed?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private void CancelClose()
    {
        CloseQuestion = null;
        _exiting = false;
    }

    [RelayCommand]
    private void ShowEnvironment()
    {
        if (_check is not null)
        {
            Page = _check;
        }
    }

    private async Task ShowStartAsync()
    {
        IsWorkOpen = false;
        CloseGroup();
        var start = createStart();
        // An event cannot await: the open runs on its own, and its check turns any failure into text on the page.
        start.FolderChosen += (_, folder) => _ = OpenFolderAsync(folder);
        start.CloneRequested += (_, _) => ShowClone();
        start.NotesRequested += (_, _) => ShowNotes();
        start.GroupChosen += (_, group) => _ = OpenGroupAsync(group);
        start.GroupEditRequested += (_, group) => ShowGroupEditor(group);
        Page = start;
        await start.LoadAsync().ConfigureAwait(true);
    }

    private void ShowClone()
    {
        if (createClone is null)
        {
            return;
        }

        var clone = createClone();
        clone.BackRequested += (_, _) => _ = ShowStartAsync();
        clone.Cloned += (_, cloned) => _ = OpenClonedAsync(cloned);
        Page = clone;
    }

    // The Notes page full-window from the start screen, with ‹ 返回 (notes-from-start).
    private void ShowNotes()
    {
        if (notes is null)
        {
            return;
        }

        if (!_notesHooked)
        {
            _notesHooked = true;
            notes.BackRequested += (_, _) => _ = ShowStartAsync();
        }

        notes.CanGoBack = true;
        notes.Refresh();
        Page = notes;
    }

    private void Enter(EnvironmentCheckViewModel check)
    {
        _check = check;
        HookWork();
        try
        {
            recent.Add(check.Folder);
        }
        catch (IOException)
        {
            // The recent list is a convenience; a data folder that cannot be written does not stop the app.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above.
        }

        RepositoryName = KeyInGroup(check.Folder) ?? check.Name;
        RepositoryPath = check.Folder;
        var isOpening = !IsWorkOpen;
        IsWorkOpen = true;
        ShowEnvironmentOf(check);
        RepoMenu = CreateRepoMenu(check.Folder);
        if (Group is not null)
        {
            groups!.Open.Enter(check.Folder);
        }

        UseExe(check);

        // 可以收尾: the merge check fetches the base branch now and then on its triggers (close-section).
        _ = merges?.OpenAsync(check.Folder);
        Page = null;
        if (isOpening && Group is null)
        {
            Shell.Start();
        }
    }

    // The exe is null while the check runs and nothing has looked for it: the repository is open then, the list reads nothing,
    // and an agent that starts looks for its own. What acts on workspaces waits, for without a list there are none.
    private void UseExe(EnvironmentCheckViewModel check)
    {
        var exe = check.ExePath ?? string.Empty;

        // The list runs the exe the check used (exe-for-the-list); the source reports its own failures on the page.
        _ = workspaces.OpenAsync(check.Folder, exe);

        // The sessions the app starts have their commands checked (sforge guard) with the same exe.
        conversations?.Use(exe, check.Folder);
        if (exe.Length == 0)
        {
            return;
        }

        // 收尾 runs sforge close with the same exe in this repository (close-section); 放棄 runs sforge abandon and 已結束
        // reads sforge archive the same way, and the Issues page sforge issue.
        closer?.Use(check.Folder, exe);
        abandoner?.Use(check.Folder, exe);
        archive?.Use(check.Folder, exe);
        issues?.Use(check.Folder, exe);
        checkRecorder?.Use(check.Folder, exe);
    }

    // "Change folder" leaves the repository, and its group, the same way the check page's Back does.
    private RepoMenuViewModel? CreateRepoMenu(string folder)
    {
        if (createRepoMenu is null)
        {
            return null;
        }

        var menu = createRepoMenu(folder);
        menu.ChangeFolderRequested += (_, _) => _ = ShowStartAsync();
        menu.EditGroupRequested += (_, _) => ShowGroupEditor(Group);
        if (Group is not null)
        {
            groups!.Status.ReadBaseBranches();
        }

        FillGroupMenu(menu);
        return menu;
    }

    // The menu belongs to the app: any full-window page hides it, and entering the app makes a new one.
    // The Notes page shows 返回 only as the full-window page; in the app it is a rail item.
    partial void OnPageChanged(object? value)
    {
        if (value is not null)
        {
            RepoMenu = null;
        }

        if (notes is not null && !ReferenceEquals(value, notes))
        {
            notes.CanGoBack = false;
        }
    }

    private void ShowEnvironmentOf(EnvironmentCheckViewModel check)
    {
        IsEnvironmentChecking = check.IsChecking;
        EnvironmentNeedsAttention = !check.IsChecking && check.OpenCount > 0;
        EnvironmentText = check.IsChecking ? check.CheckingText
            : EnvironmentNeedsAttention ? localizer.Format("top.environmentNeed", check.OpenCount)
            : localizer.Get("top.environmentOk");

        // The start page starts new tasks only where the check found Claude Code (new-task-unavailable). While a check runs,
        // what the last one found holds: it is of this computer, not of the repository.
        if (!check.IsChecking)
        {
            claude?.Set(check.Report);
        }
    }
}
