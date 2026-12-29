using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Mentions;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The start page: one box that starts work, where the app opens and where 新工作 leads from every page (start-landing,
/// new-task-button-place decisions). A singleton that subscribes to the hub once, so unsent text stays.
/// </summary>
public partial class HomeViewModel : ObservableObject, IMessageBoxOwner
{
    private readonly ForgeHub _hub;
    private readonly Localizer _localizer;
    private readonly IConversations? _conversations;
    private readonly IClaudeAvailability? _claude;
    private readonly IOpenGroup? _openGroup;
    private readonly IFileSystem? _files;

    // The new tasks that are not sent, of the group's repositories that are not shown; the box keeps what is written in them.
    private readonly KeptByRepository<NewTaskDraft> _drafts;

    // The box's key of the new task that shows; each gets a key of its own.
    private string _boxKey = "home-1";
    private int _boxCount = 1;

    // Where the new task starts when the developer picked another repository than the current one; and whether the page
    // itself changes the choice.
    private string? _chosenPath;
    private bool _isChoosing;

    /// <param name="conversations">Starts the chat of the new task; null leaves 開始 disabled.</param>
    /// <param name="claude">Whether Claude Code was found; null counts as found.</param>
    /// <param name="groups">Gives the repositories to start in; <paramref name="files"/> says whether their folders are there.</param>
    public HomeViewModel(
        ForgeHub hub,
        Localizer localizer,
        IConversations? conversations = null,
        IClaudeAvailability? claude = null,
        IOpenGroup? groups = null,
        IFileSystem? files = null,
        MessageBoxServices? box = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        if (groups is not null)
        {
            ArgumentNullException.ThrowIfNull(files);
        }

        _hub = hub;
        _localizer = localizer;
        _conversations = conversations;
        _claude = claude;
        _openGroup = groups;
        _files = files;
        _drafts = new(hub.State.RepositoryPath);
        Box = new MessageBoxViewModel(box ?? MessageBoxServices.TextOnly(localizer), this);
        Box.Show(_boxKey);
        Box.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MessageBoxViewModel.Text))
            {
                OnPropertyChanged(nameof(NewTaskText));
            }
        };
        Box.Edited += (_, _) =>
        {
            if (IsEmpty)
            {
                NewTaskErrorText = null;
            }
        };
        if (claude is not null)
        {
            claude.Changed += (_, _) =>
            {
                OnPropertyChanged(nameof(IsNewTaskAvailable));
                OnPropertyChanged(nameof(IsBoxEnabled));
                OnPropertyChanged(nameof(NewTaskUnavailableText));
                ShowBox();
            };
        }

        hub.Changed += (_, e) =>
        {
            if (!e.IsConversationOnly)
            {
                Build(e.State);
            }
        };
        if (groups is not null)
        {
            groups.Changed += (_, _) => Build(_hub.State);
        }

        Build(hub.State);
    }

    /// <summary>The box that starts work.</summary>
    public MessageBoxViewModel Box { get; }

    /// <summary>Ctrl+Enter and 開始: the box's own.</summary>
    public IAsyncRelayCommand StartNewTaskCommand => Box.SendCommand;

    IReadOnlyList<MentionRepository> IMessageBoxOwner.Repositories => MentionRepositories.Of(_hub.State, NewTaskRepository?.Path);

    // The agent picks the type and the name of the task from the text (send-without-text).
    bool IMessageBoxOwner.NeedsText => true;

    // 開在 may still change, and a mark must keep meaning the same file (mention-design).
    bool IMessageBoxOwner.NamesRepositories => NewTaskRepositories.Count > 0;

    void IMessageBoxOwner.PickMode(PermissionMode mode)
    {
        // The start page has no permission button.
    }

    void IMessageBoxOwner.RetryMode()
    {
        // Nor a switch that could fail.
    }

    /// <summary>"要做什麼？" (HomePageTitle).</summary>
    public string Title => _localizer.Get("home.title");

    /// <summary>The box belongs under the keyboard: the page was shown, or shown again (NewTaskBox).</summary>
    public event EventHandler? BoxFocusRequested;

    /// <summary>A new task started: the window shows its chat beside the workspace list, in its repository (after-start).</summary>
    public event EventHandler<OpenTarget>? OpenRequested;

    /// <summary>The repositories a new task can start in (NewTaskRepoComboBox); empty without a group.</summary>
    [ObservableProperty]
    private IReadOnlyList<RepositoryChoice> _newTaskRepositories = [];

    /// <summary>Where the next new task starts: the current repository until the developer picks another one.</summary>
    [ObservableProperty]
    private RepositoryChoice? _newTaskRepository;

    /// <summary>The new-task box (NewTaskBox): one sentence of what to do (new-task-entry).</summary>
    public string NewTaskText
    {
        get => Box.Text;
        set => Box.Text = value;
    }

    private bool IsEmpty => string.IsNullOrWhiteSpace(Box.Text) && Box.Attachments.Count == 0;

    /// <summary>Why the last start failed (NewTaskError); null after another start, and once the text it speaks of is gone.</summary>
    [ObservableProperty]
    private string? _newTaskErrorText;

    /// <summary>True from 開始 until the chat is there or failed: the box is locked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBoxEnabled))]
    [NotifyPropertyChangedFor(nameof(NewTaskStartLabel))]
    private bool _isStarting;

    /// <summary>False when Claude Code was not found: the box and 開始 are disabled and the reason shows.</summary>
    public bool IsNewTaskAvailable => _claude?.IsAvailable ?? true;

    public bool IsBoxEnabled => IsNewTaskAvailable && !IsStarting;

    /// <summary>The reason the box is disabled (NewTaskUnavailableText); null while it is available.</summary>
    public string? NewTaskUnavailableText => IsNewTaskAvailable ? null : _localizer.Get("home.unavailable");

    /// <summary>The box's placeholder.</summary>
    public string NewTaskPlaceholder => _localizer.Get("home.placeholder");

    /// <summary>The hint under the box (NewTaskHint).</summary>
    public string NewTaskHint => _localizer.Get(_openGroup?.Current is null ? "home.hint" : "home.hintGroup");

    /// <summary>The label of NewTaskRepoComboBox.</summary>
    public string NewTaskRepositoryLabel => _localizer.Get("home.repository");

    /// <summary>The 開始 button (NewTaskStart).</summary>
    public string NewTaskStartLabel => _localizer.Get(IsStarting ? "home.starting" : "home.start");

    /// <summary>The shell shows the page, also when it shows already.</summary>
    internal void FocusBox() => BoxFocusRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Starts a chat that opens a new task in the chosen repository and asks the window to show it. The box empties itself then;
    /// a start that failed keeps what is in it and the choice, and says why.
    /// </summary>
    async Task<MessageSendResult> IMessageBoxOwner.SendAsync(string key, string message, bool isConfirmed)
    {
        var home = RepositoryHome.Of(_hub);
        var chosen = NewTaskRepository;
        var hasAttachments = Box.Attachments.Count > 0;
        var before = _hub.State.Sessions.Select(s => s.SessionId).ToHashSet();
        NewTaskErrorText = null;
        IsStarting = true;
        Guid? id;
        try
        {
            id = await _conversations!.StartNewTaskAsync(chosen?.Path, message).ConfigureAwait(true);
        }
        finally
        {
            IsStarting = false;
        }

        var error = id is null ? ErrorOf(chosen?.Path ?? home.Repository, before, message, hasAttachments) : null;

        // The box shows the text of another repository by now; the developer is somewhere else.
        if (!home.IsCurrent)
        {
            if (_drafts.Of(home.Repository) is { } draft && draft.Key == key)
            {
                _drafts.Put(home.Repository, id is null ? draft with { Error = error } : new NewTaskDraft(key, null, null));
            }

            return new MessageSendResult(id is not null);
        }

        if (id is not { } session)
        {
            // The box was locked while it started, which took the focus from it.
            NewTaskErrorText = error;
            FocusBox();
            return new MessageSendResult(false);
        }

        Choose(null);
        OpenRequested?.Invoke(this, new ChatTarget(chosen?.Path ?? home.Repository ?? string.Empty, session, ChatFocus.Composer));
        return new MessageSendResult(true);
    }

    private void ShowBox()
    {
        Box.Placeholder = NewTaskPlaceholder;
        Box.ButtonText = NewTaskStartLabel;
        Box.IsEnabled = IsBoxEnabled;
        Box.IsReady = _conversations is not null && NewTaskRepository is not { CanStart: false };

        // Ctrl+Enter 開始 · Ctrl+V 貼圖片、檔案 · … · what a start does.
        var hint = NewTaskHint;
        var at = hint.IndexOf(" · ", StringComparison.Ordinal);
        Box.Hint = string.Concat(hint.AsSpan(0, at), " · " + _localizer.Get("box.hint.extras"), hint.AsSpan(at));
    }

    // "沒有開始：claude is gone。文字還在，…": the failed chat on the hub has the reason.
    private string ErrorOf(string? repository, HashSet<Guid> before, string request, bool hasAttachments)
    {
        var failed = ChatsViewModel.FailedStart(_hub.State, repository, before, NewTaskPrompt.Compose(request));
        return _localizer.Format(
            hasAttachments ? "home.notStartedWithAttachments" : "home.notStarted",
            failed is null ? _localizer.Get("home.noReason") : WorkspacesViewModel.Reason(_localizer, failed).TrimEnd('.', '。'));
    }

    partial void OnIsStartingChanged(bool value) => ShowBox();

    // The list of the combo box clears the choice while it gets new items; the page keeps it.
    partial void OnNewTaskRepositoryChanged(RepositoryChoice? value)
    {
        if (!_isChoosing && value is not null)
        {
            _chosenPath = RepositoryPaths.Same(value.Path, _hub.State.RepositoryPath) ? null : value.Path;
        }

        ShowBox();
    }

    // The repository at the path, else the current one.
    private void Choose(string? path)
    {
        _chosenPath = path;
        _isChoosing = true;
        NewTaskRepository = NewTaskRepositories.FirstOrDefault(r => RepositoryPaths.Same(r.Path, path))
            ?? NewTaskRepositories.FirstOrDefault(r => RepositoryPaths.Same(r.Path, _hub.State.RepositoryPath));
        _isChoosing = false;
    }

    // The choice follows the current repository until the developer picks another one; both go with the text.
    private void Build(HubState state)
    {
        var isSwitched = _drafts.HasSwitched(state, () => new NewTaskDraft(_boxKey, _chosenPath, NewTaskErrorText), out var found, out var isLeftKept);
        if (isSwitched && (found is not null || isLeftKept))
        {
            _boxKey = found?.Key ?? "home-" + ++_boxCount;
            Box.Show(_boxKey);
            NewTaskErrorText = found?.Error;
        }

        List<RepositoryChoice> choices = _openGroup?.Current is { } group ? RepositoryChoice.Of(state, group, _files!, _localizer) : [];
        if (!choices.SequenceEqual(NewTaskRepositories))
        {
            NewTaskRepositories = choices;
            OnPropertyChanged(nameof(NewTaskHint));
        }

        Choose(isSwitched ? found?.Repository : _chosenPath);
        ShowBox();
    }

    /// <summary>The box's key of what is not sent, where it would start (null for the repository that it is kept for), and why it did not.</summary>
    private sealed record NewTaskDraft(string Key, string? Repository, string? Error);
}
