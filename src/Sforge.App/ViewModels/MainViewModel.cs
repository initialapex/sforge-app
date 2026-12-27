using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>The shell: navigation rail with the counts of what waits, and the current page.</summary>
public partial class MainViewModel : ObservableObject
{
    private const string NewTask = "NewTaskButton";

    private readonly Localizer _localizer;
    private readonly ChatsViewModel? _chats;
    private readonly IReadOnlyList<NavigationItem> _items;

    /// <param name="hub">The hub the rail's counts read; null shows no count.</param>
    /// <param name="chats">The 對話 page that <see cref="NewChatCommand"/> (Ctrl+N) opens with a new draft.</param>
    /// <param name="home">The start page, whose box takes the focus whenever the page shows.</param>
    public MainViewModel(INavigationService navigation, Localizer localizer, ForgeHub? hub = null, ChatsViewModel? chats = null, HomeViewModel? home = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
        _chats = chats;
        Home = home;
        Title = localizer.Get("app.title");
        _items =
        [
            new NavigationItem(localizer.Get("nav.newTask"), "Plus", NewTask, ShowHome) { IsAction = true, ToolTipText = localizer.Get("nav.newTaskTip") },
            new NavigationItem(localizer.Get("nav.workspaces"), "FolderOutline", "NavWorkspaces", () => navigation.NavigateTo<WorkspacesViewModel>()),
            new NavigationItem(localizer.Get("nav.issues"), "RecordCircleOutline", "NavIssues", () => navigation.NavigateTo<IssuesViewModel>()),
            new NavigationItem(localizer.Get("nav.chat"), "MessageOutline", "NavChat", () => navigation.NavigateTo<ChatsViewModel>()) { IsCountIncluded = true },
            new NavigationItem(localizer.Get("nav.notes"), "NoteTextOutline", "NavNotes", () => navigation.NavigateTo<NotesViewModel>()),
        ];

        if (hub is not null)
        {
            hub.Changed += (_, e) =>
            {
                if (!e.IsConversationOnly)
                {
                    ShowCounts(e.State);
                }
            };
            ShowCounts(hub.State);
        }

        void ShowHome()
        {
            navigation.NavigateTo<HomeViewModel>();
            home?.FocusBox();
        }
    }

    public string Title { get; }

    /// <summary>The start page; it stays the same one, so its unsent text does too.</summary>
    public HomeViewModel? Home { get; }

    /// <summary>The rail from top to bottom.</summary>
    public IReadOnlyList<NavigationItem> NavigationItems => _items;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWorkspacesPageShown))]
    [NotifyPropertyChangedFor(nameof(IsChatsPageShown))]
    [NotifyPropertyChangedFor(nameof(OtherPage))]
    private object? _currentViewModel;

    /// <summary>True on the workspaces page: the window shows it in place of <see cref="OtherPage"/>.</summary>
    public bool IsWorkspacesPageShown => CurrentViewModel is WorkspacesViewModel;

    /// <summary>
    /// The workspaces page once it was shown. It stays in the window as the 對話 page does: the selected row, the place in
    /// the list, and the chat with its unsent text are there when the developer comes back.
    /// </summary>
    [ObservableProperty]
    private WorkspacesViewModel? _workspacesPage;

    /// <summary>True on the 對話 page: the window shows it in place of <see cref="OtherPage"/>.</summary>
    public bool IsChatsPageShown => CurrentViewModel is ChatsViewModel;

    /// <summary>
    /// The 對話 page. It stays in the window while other pages show, so its web page keeps the
    /// conversation, the composer's unsent text, the opened tool outputs and the draft's prompt.
    /// </summary>
    public ChatsViewModel? Chats => _chats;

    /// <summary>The current page when it is not one that stays in the window; null on those.</summary>
    public object? OtherPage => CurrentViewModel is ChatsViewModel or WorkspacesViewModel ? null : CurrentViewModel;

    // True while the rail follows a page another screen opened: the page is shown already.
    private bool _followingPage;

    [ObservableProperty]
    private NavigationItem? _selectedNavigationItem;

    private NavigationItem Workspaces => Item("NavWorkspaces");

    private NavigationItem Chat => Item("NavChat");

    /// <summary>A click on a rail item, also the selected one.</summary>
    [RelayCommand]
    private void ShowNavigationItem(NavigationItem item)
    {
        if (ReferenceEquals(item, SelectedNavigationItem))
        {
            // Selecting it again raises no change, so navigate here.
            item.Navigate();
        }
        else
        {
            SelectedNavigationItem = item;
        }
    }

    /// <summary>Ctrl+N on any page: shows the 對話 page with a selected new-chat draft and its prompt focused.</summary>
    [RelayCommand]
    private void NewChat()
    {
        ShowNavigationItem(Chat);
        _chats?.NewChatCommand.Execute(null);
    }

    /// <summary>A repository or a group was opened, Ctrl+0: the start page. What waits moves nobody (start-landing).</summary>
    public void Start() => Show(NewTask);

    /// <summary>Shows the page of the rail item with this AutomationId, also when it is the selected one.</summary>
    public void Show(string automationId) => ShowNavigationItem(Item(automationId));

    /// <summary>
    /// The current repository changed within the group: the selected rail item shows its page again, so a page
    /// that reads when it shows reads the new repository.
    /// </summary>
    public void ShowSelectedAgain()
    {
        var before = CurrentViewModel;
        SelectedNavigationItem?.Navigate();

        // The Issues page is one instance, so showing it again raises no change.
        if (before is IssuesViewModel issues && ReferenceEquals(before, CurrentViewModel))
        {
            _ = issues.ShowAsync();
        }
    }

    partial void OnSelectedNavigationItemChanged(NavigationItem? value)
    {
        if (!_followingPage)
        {
            value?.Navigate();
        }
    }

    // The workspaces page and the 對話 page are opened from other screens too: their rail item follows. The Issues page reads
    // its list every time it shows (refresh-trigger).
    partial void OnCurrentViewModelChanged(object? oldValue, object? newValue)
    {
        (oldValue as WorkspacesViewModel)?.IsShown = false;
        switch (newValue)
        {
            case WorkspacesViewModel workspaces:
                WorkspacesPage = workspaces;
                workspaces.IsShown = true;
                Follow(Workspaces);
                break;
            case ChatsViewModel:
                Follow(Chat);
                break;
            case IssuesViewModel issues:
                _ = issues.ShowAsync();
                break;
        }
    }

    // Selects the item without showing its page.
    private void Follow(NavigationItem item)
    {
        _followingPage = true;
        try
        {
            SelectedNavigationItem = item;
        }
        finally
        {
            _followingPage = false;
        }
    }

    // count-scope: every number is the count of rows that wait (WorkRows). 工作區 has the total, of all repositories in a group,
    // and the chats' number is a part of it (single-repo-chats decision).
    private void ShowCounts(HubState state)
    {
        var chats = WorkRows.Of(state).Count(r => r is { IsWaiting: true, Kind: WorkRowKind.Chat });
        var all = WorkRows.CountWaiting(state);
        var isGroup = state.Others.Count > 0;
        Show(Workspaces, all, "nav.workspacesAllPending", _localizer.Format(isGroup ? "nav.workspacesAllTip" : "nav.workspacesTip", all));
        Show(Chat, chats, "nav.chatPending", isGroup ? _localizer.Format("nav.chatGroupTip", chats, FolderName(state.RepositoryPath), all) : _localizer.Format("nav.chatTip", chats, all));

        void Show(NavigationItem item, int count, string nameKey, string toolTip)
        {
            item.Count = count;
            item.AccessibleName = count > 0 ? _localizer.Format(nameKey, count) : item.Title;
            item.ToolTipText = count > 0 ? toolTip : null;
        }
    }

    private static string FolderName(string? repository) => Path.GetFileName(Path.TrimEndingDirectorySeparator(repository ?? string.Empty));

    private NavigationItem Item(string automationId) => _items.Single(i => i.AutomationId == automationId);
}
