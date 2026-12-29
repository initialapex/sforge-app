using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;

namespace Sforge.App.ViewModels;

/// <summary>What stands beside the list: nothing, the content, or the chat of the selected row (right-side-structure decision).</summary>
public partial class WorkspacesViewModel
{
    // The list had the workspace whose chat shows: when it is gone from there, the workspace has ended.
    private bool _isRightListed;
    private bool _isTracking;

    // The worktree of the workspace whose chat shows.
    private string? _chatFolder;

    /// <summary>The content of a workspace, live or finished.</summary>
    public WorkspaceDetailViewModel? Detail => _opener as WorkspaceDetailViewModel;

    /// <summary>What the agents of the workspace do, above its content and its chat alike (shared-stage decision).</summary>
    public StageViewModel? Stage { get; }

    /// <summary>The chat; its web page stays loaded while something else shows.</summary>
    public ChatPanelViewModel? ChatSide => _chat as ChatPanelViewModel;

    public bool ShowsNothing => _right.Kind == RightSideKind.None;

    public bool ShowsContent => _right.Kind == RightSideKind.Content;

    public bool ShowsChat => _right.Kind == RightSideKind.Chat;

    /// <summary>True while this is the page of the window; the shell sets it.</summary>
    public bool IsShown
    {
        get;
        set
        {
            field = value;
            ShowRight();
            if (value)
            {
                // What was typed on another page is no change of the hub.
                _waiting?.Refresh();
            }
        }
    }

    /// <summary>內容 beside 對話.</summary>
    public string ContentLabel { get; }

    /// <summary>The title of what the chat belongs to (DetailTitle): a header that stays where the content has it.</summary>
    [ObservableProperty]
    private string? _chatTitle;

    /// <summary>"sforge · 20261220-title-bar · feat/title-bar", or that the chat has no workspace.</summary>
    [ObservableProperty]
    private string? _chatSubText;

    /// <summary>True when the chat is a workspace's, which has content too.</summary>
    [ObservableProperty]
    private bool _hasContent;

    /// <summary>The new task whose chat shows, for 移除; null for any other chat, and while its workspace is being created.</summary>
    [ObservableProperty]
    private PendingRowViewModel? _removableTask;

    /// <summary>移除 of a new task (PendingRemove-…).</summary>
    public string RemoveLabel => _localizer.Get("workspaces.pending.remove");

    /// <summary>What to do while nothing is selected (WorkspacesNoneSelected).</summary>
    [ObservableProperty]
    private string _noneText = string.Empty;

    /// <summary>"看第一件等你的（F8）" (WorkspacesShowWaiting); null while nothing waits.</summary>
    [ObservableProperty]
    private string? _showWaitingText;

    /// <summary>"下一件" of the header of 等你 (WorkspacesNextWaiting).</summary>
    public string NextLabel { get; }

    /// <summary>下一件, and 看第一件等你的: the window goes on as with F8.</summary>
    public event EventHandler? NextRequested;

    /// <summary>Something was opened beside the list: its row belongs in sight.</summary>
    internal event EventHandler? RowOpened;

    [RelayCommand]
    private void OpenNext() => NextRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>What shows on the right, from which F8 goes on; null while nothing does.</summary>
    internal WaitAddress? Shown => _right.IsFinished ? null : _right.Address;

    /// <summary>內容 beside 對話 (DetailShowContent).</summary>
    [RelayCommand]
    private void ShowContent()
    {
        if (_right.Address is { WorkspaceId: { } id } address)
        {
            Go(new WorkspaceTarget(address.Repository, id));
        }
    }

    /// <summary>移除 of a new task: only its row goes, the chat stays on the 對話 page (pending-remove).</summary>
    [RelayCommand]
    private void RemovePending(PendingRowViewModel row)
    {
        _hub.Apply(new PendingTaskRemoved(row.SessionId, _time.GetUtcNow()));
        if (_right.Address?.SessionId == row.SessionId)
        {
            _right.Clear();
        }
    }

    private void OnRightChanged()
    {
        _isRightListed = false;
        _waiting?.Leave();
        ShowRight();
        if (_isTracking)
        {
            return;
        }

        if (!ShowsNothing)
        {
            ShowFinished = _right.IsFinished;
        }

        Build(_hub.State);
    }

    private void ShowRight()
    {
        Detail?.IsShown = IsShown && ShowsContent;
        ChatSide?.IsShown = IsShown && ShowsChat;
        Stage?.IsShown = IsShown && !ShowsNothing;
        OnPropertyChanged(nameof(ShowsNothing));
        OnPropertyChanged(nameof(ShowsContent));
        OnPropertyChanged(nameof(ShowsChat));
    }

    private RightSideKind ShownOf(string? repository, string? workspaceId, Guid? sessionId, bool isFinished) =>
        _right.IsFinished == isFinished && WaitingRows.IsSame(_right.Address, new WaitAddress(repository ?? _hub.State.RepositoryPath ?? string.Empty, workspaceId, sessionId)) ? _right.Kind : RightSideKind.None;

    // Before the rows are built: what is of another repository than the current one, or has ended, is not selected any more.
    // A content that ended clears itself, for its page may be in the middle of something.
    private void TrackRight(HubState state)
    {
        if (_right.Address is not { } address)
        {
            return;
        }

        var isListed = state.Workspaces.Any(w => w.Id == address.WorkspaceId);
        var hasEnded = ShowsChat && state.Loaded && (address.SessionId is { } session
            ? !state.Sessions.Any(s => s.SessionId == session && !s.HiddenFromChats)
            : !isListed && _isRightListed);
        _isRightListed |= isListed;
        _isTracking = true;
        try
        {
            if (!RepositoryPaths.Same(address.Repository, state.RepositoryPath ?? string.Empty))
            {
                _right.Clear();
            }
            else if (hasEnded)
            {
                var title = ChatTitle;
                _right.Clear();
                if (IsShown && address.WorkspaceId is not null)
                {
                    _notifications?.Show(_localizer.Format("wsDetail.ended", title ?? address.WorkspaceId));
                }
            }
        }
        finally
        {
            _isTracking = false;
        }

        BuildChatHeader(state);
    }

    private void BuildChatHeader(HubState state)
    {
        if (!ShowsChat || _right.Address is not { } address)
        {
            return;
        }

        var repository = _openGroup?.Current is { } group
            ? group.Folders.Zip(RepositoryNames.Keys(group.Folders)).FirstOrDefault(f => RepositoryPaths.Same(f.First, address.Repository)).Second
            : null;
        HasContent = address.WorkspaceId is not null;
        RemovableTask = null;
        _chatFolder = null;
        if (address.WorkspaceId is { } id)
        {
            var workspace = state.Workspaces.FirstOrDefault(w => w.Id == id);
            ChatTitle = workspace?.Title ?? id;
            ChatSubText = Join(repository, id, workspace?.Branch);
            _chatFolder = workspace?.Path;
        }
        else if (state.Sessions.FirstOrDefault(s => s.SessionId == address.SessionId) is { } session)
        {
            ChatTitle = ChatsViewModel.TitleOf(state, session, _localizer);
            var row = session is { IsNewTask: true, HiddenFromPending: false } ? WorkRows.Of(state).FirstOrDefault(r => r.SessionId == session.SessionId) : null;
            var hasFailed = row?.Activity == SessionActivity.Failed;
            ChatSubText = Join(repository, _localizer.Get(row is null ? "workspaces.chat.alone" : hasFailed ? "workspaces.chat.taskFailed" : "workspaces.chat.task"));
            RemovableTask = row is not null && Row(state, row, address.Repository, repository)?.View is PendingRowViewModel { CanRemove: true } pending ? pending : null;
        }

        OpenChatFolderCommand.NotifyCanExecuteChanged();
        OpenChatTerminalCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The folder button of the chat's header, as the content's (DetailOpenFolder).</summary>
    [RelayCommand(CanExecute = nameof(HasChatFolder))]
    private void OpenChatFolder() => Detail?.OpenFolderAt(_chatFolder!);

    /// <summary>The terminal button of the chat's header (DetailOpenTerminal).</summary>
    [RelayCommand(CanExecute = nameof(HasChatFolder))]
    private void OpenChatTerminal() => Detail?.OpenTerminalAt(_chatFolder!);

    private bool HasChatFolder() => _chatFolder is not null;

    private void ShowNone()
    {
        var waits = !ShowFinished && Groups.Any(g => g.IsWaiting);
        ShowWaitingText = waits ? _localizer.Get("workspaces.none.showWaiting") : null;
        NoneText = ShowFinished ? _localizer.Get("workspaces.none.finished")
            : IsLoading ? string.Empty
            : ErrorText is not null ? _localizer.Get("workspaces.none.error")
            : IsEmpty || (Repositories.Count > 0 && _liveCount == 0) ? _localizer.Get("workspaces.none.empty")
            : _localizer.Get("workspaces.none");
    }
}
