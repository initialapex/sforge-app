using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The start page: one box that starts work, where the app opens and where 新工作 leads from every page (start-landing,
/// new-task-button-place decisions). A singleton that subscribes to the hub once, so unsent text stays.
/// </summary>
public partial class HomeViewModel : ObservableObject
{
    private readonly ForgeHub _hub;
    private readonly Localizer _localizer;
    private readonly IConversations? _conversations;
    private readonly IClaudeAvailability? _claude;
    private readonly IOpenGroup? _openGroup;
    private readonly IFileSystem? _files;

    // The new tasks that are not sent, of the group's repositories that are not shown.
    private readonly KeptByRepository<NewTaskDraft> _drafts;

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
        IFileSystem? files = null)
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
        if (claude is not null)
        {
            claude.Changed += (_, _) =>
            {
                OnPropertyChanged(nameof(IsNewTaskAvailable));
                OnPropertyChanged(nameof(IsBoxEnabled));
                OnPropertyChanged(nameof(NewTaskUnavailableText));
                StartNewTaskCommand.NotifyCanExecuteChanged();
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
    [NotifyCanExecuteChangedFor(nameof(StartNewTaskCommand))]
    private RepositoryChoice? _newTaskRepository;

    /// <summary>The new-task box (NewTaskBox): one sentence of what to do (new-task-entry).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartNewTaskCommand))]
    private string _newTaskText = string.Empty;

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
    /// Ctrl+Enter and 開始: starts a chat that opens a new task in the chosen repository, clears the box, and asks the window
    /// to show the chat. A start that failed keeps the text and the choice, and says why.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStartNewTask))]
    private async Task StartNewTaskAsync()
    {
        var home = RepositoryHome.Of(_hub);
        var chosen = NewTaskRepository;
        var (text, request) = (NewTaskText, NewTaskText.Trim());
        var before = _hub.State.Sessions.Select(s => s.SessionId).ToHashSet();
        NewTaskErrorText = null;
        IsStarting = true;
        Guid? id;
        try
        {
            id = await _conversations!.StartNewTaskAsync(chosen?.Path, request).ConfigureAwait(true);
        }
        finally
        {
            IsStarting = false;
        }

        var error = id is null ? ErrorOf(chosen?.Path ?? home.Repository, before, request) : null;

        // The box shows the text of another repository by now; the developer is somewhere else.
        if (!home.IsCurrent)
        {
            if (_drafts.Of(home.Repository) is { } draft && draft.Text == text)
            {
                _drafts.Put(home.Repository, id is null ? draft with { Error = error } : new NewTaskDraft(string.Empty, null, null));
            }

            return;
        }

        if (id is not { } session)
        {
            // The box was locked while it started, which took the focus from it.
            NewTaskErrorText = error;
            FocusBox();
            return;
        }

        NewTaskText = string.Empty;
        Choose(null);
        OpenRequested?.Invoke(this, new ChatTarget(chosen?.Path ?? home.Repository ?? string.Empty, session, ChatFocus.Composer));
    }

    private bool CanStartNewTask() =>
        _conversations is not null && IsNewTaskAvailable && NewTaskRepository is not { CanStart: false } && !string.IsNullOrWhiteSpace(NewTaskText);

    // "沒有開始：claude is gone。文字還在，…": the failed chat on the hub has the reason.
    private string ErrorOf(string? repository, HashSet<Guid> before, string request)
    {
        var failed = ChatsViewModel.FailedStart(_hub.State, repository, before, NewTaskPrompt.Compose(request));
        return _localizer.Format(
            "home.notStarted",
            failed is null ? _localizer.Get("home.noReason") : WorkspacesViewModel.Reason(_localizer, failed).TrimEnd('.', '。'));
    }

    partial void OnNewTaskTextChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            NewTaskErrorText = null;
        }
    }

    // The list of the combo box clears the choice while it gets new items; the page keeps it.
    partial void OnNewTaskRepositoryChanged(RepositoryChoice? value)
    {
        if (!_isChoosing && value is not null)
        {
            _chosenPath = RepositoryPaths.Same(value.Path, _hub.State.RepositoryPath) ? null : value.Path;
        }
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
        var isSwitched = _drafts.HasSwitched(state, () => new NewTaskDraft(NewTaskText, _chosenPath, NewTaskErrorText), out var found, out var isLeftKept);
        if (isSwitched && (found is not null || isLeftKept))
        {
            NewTaskText = found?.Text ?? string.Empty;
            NewTaskErrorText = found?.Error;
        }

        List<RepositoryChoice> choices = _openGroup?.Current is { } group
            ? GroupRepository.Of(state, group, _files!).ConvertAll(p => new RepositoryChoice(p.Key, p.Path)
            {
                Label = p.IsUnreadable ? _localizer.Format("home.unreadable", p.Key)
                    : p.IsCurrent ? _localizer.Format("home.current", p.Key)
                    : p.Key,
                CanStart = !p.IsUnreadable,
            })
            : [];
        if (!choices.SequenceEqual(NewTaskRepositories))
        {
            NewTaskRepositories = choices;
            OnPropertyChanged(nameof(NewTaskHint));
        }

        Choose(isSwitched ? found?.Repository : _chosenPath);
    }

    /// <summary>What is typed and not sent, where it would start (null for the repository that it is kept for), and why it did not.</summary>
    private sealed record NewTaskDraft(string Text, string? Repository, string? Error);
}
