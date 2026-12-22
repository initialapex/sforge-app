using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>The shell: navigation rail with the counts of what waits, the current page, and the chat panel.</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly Localizer _localizer;
    private readonly ChatsViewModel? _chats;
    private readonly ObservableCollection<NavigationItem> _items;

    // 總覽, in the rail only while a repository group is open (overview-page).
    private readonly NavigationItem _overview;

    // Landing decision: after Start, the first full read picks the page unless the developer already chose one.
    private bool _awaitingLanding;
    private bool _selectingForLanding;

    /// <param name="hub">The hub the rail's counts and the landing rule read; null shows no count.</param>
    /// <param name="chats">The 對話 page that <see cref="NewChatCommand"/> (Ctrl+N) opens with a new draft.</param>
    public MainViewModel(INavigationService navigation, Localizer localizer, ChatPanelViewModel chatPanel, ForgeHub? hub = null, ChatsViewModel? chats = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
        _chats = chats;
        Title = localizer.Get("app.title");
        ChatPanel = chatPanel;
        _overview = new NavigationItem(localizer.Get("nav.overview"), "ViewDashboardOutline", "NavOverview", () => navigation.NavigateTo<OverviewViewModel>())
        {
            ToolTipText = "Ctrl+0",
        };
        _items =
        [
            new NavigationItem(localizer.Get("nav.inbox"), "Inbox", "NavInbox", () => navigation.NavigateTo<InboxViewModel>()),
            new NavigationItem(localizer.Get("nav.workspaces"), "FolderOutline", "NavWorkspaces", () => navigation.NavigateTo<WorkspacesViewModel>()),
            new NavigationItem(localizer.Get("nav.issues"), "RecordCircleOutline", "NavIssues", () => navigation.NavigateTo<IssuesViewModel>()),
            new NavigationItem(localizer.Get("nav.chat"), "MessageOutline", "NavChat", () => navigation.NavigateTo<ChatsViewModel>()),
            new NavigationItem(localizer.Get("nav.notes"), "NoteTextOutline", "NavNotes", () => navigation.NavigateTo<NotesViewModel>()),
        ];

        if (hub is not null)
        {
            hub.Changed += (_, e) =>
            {
                if (!e.IsConversationOnly)
                {
                    OnHubChanged(e.State);
                }
            };
            OnHubChanged(hub.State);
        }
    }

    public string Title { get; }

    /// <summary>The rail from top to bottom; 總覽 comes and goes with the group, the other items stay.</summary>
    public IReadOnlyList<NavigationItem> NavigationItems => _items;

    public ChatPanelViewModel ChatPanel { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChatPanelShown))]
    [NotifyPropertyChangedFor(nameof(IsChatsPageShown))]
    [NotifyPropertyChangedFor(nameof(OtherPage))]
    private object? _currentViewModel;

    /// <summary>
    /// False on the 對話 page, whose middle is the same conversation (chat-page-layout), on the detail page of a
    /// finished workshop, which has no chat (finished-design), and on 總覽, which belongs to no single repository.
    /// </summary>
    public bool IsChatPanelShown => CurrentViewModel is not ChatsViewModel and not OverviewViewModel and not WorkspaceDetailViewModel { IsFinished: true };

    /// <summary>True on the 對話 page: the window shows it in place of <see cref="OtherPage"/>.</summary>
    public bool IsChatsPageShown => CurrentViewModel is ChatsViewModel;

    /// <summary>
    /// The 對話 page. It stays in the window while other pages show, like the chat panel, so its web page keeps the
    /// conversation, the composer's unsent text, the opened tool outputs and the draft's prompt.
    /// </summary>
    public ChatsViewModel? Chats => _chats;

    /// <summary>The current page when it is not the 對話 page; null on that page, which <see cref="Chats"/> shows.</summary>
    public object? OtherPage => CurrentViewModel is ChatsViewModel ? null : CurrentViewModel;

    // True while the rail follows a page another screen opened: the page is shown already.
    private bool _followingPage;

    [ObservableProperty]
    private NavigationItem? _selectedNavigationItem;

    private NavigationItem Inbox => Item("NavInbox");

    private NavigationItem Chat => Item("NavChat");

    /// <summary>A click on a rail item, also the selected one: it shows that item's page again (from the detail page).</summary>
    [RelayCommand]
    private void ShowNavigationItem(NavigationItem item)
    {
        if (ReferenceEquals(item, SelectedNavigationItem))
        {
            // Selecting it again raises no change, so navigate here; it is still the developer's choice of page.
            _awaitingLanding = false;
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

    /// <summary>
    /// Called once when a repository is entered: shows the workspace list; the first full read then switches to the
    /// inbox when something waits, unless the developer chose a page before it (landing decision).
    /// </summary>
    public void Start()
    {
        Select(Item("NavWorkspaces"));
        _awaitingLanding = true;
    }

    /// <summary>
    /// Shows 總覽: when a group was opened, and on Ctrl+0. No read moves the developer from it, because it shows what
    /// waits itself. Nothing while no group is open.
    /// </summary>
    public void ShowOverview()
    {
        if (_items.Contains(_overview))
        {
            ShowNavigationItem(_overview);
        }
    }

    /// <summary>Shows the page of the rail item with this AutomationId, also when it is the selected one.</summary>
    public void Show(string automationId) => ShowNavigationItem(Item(automationId));

    /// <summary>
    /// The current repository changed within the group: the selected rail item shows its page again, so a detail page
    /// falls back to its list and a page that reads when it shows reads the new repository.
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

    /// <summary>Selects the rail item and runs <paramref name="open"/>, which shows a page that belongs under it (a workspace's detail).</summary>
    public void ShowUnder(string automationId, Action open)
    {
        ArgumentNullException.ThrowIfNull(open);
        Follow(Item(automationId));
        open();
    }

    partial void OnSelectedNavigationItemChanged(NavigationItem? value)
    {
        if (!_selectingForLanding)
        {
            // A page the developer chose stays: no read changes it any more.
            _awaitingLanding = false;
        }

        if (!_followingPage)
        {
            value?.Navigate();
        }
    }

    // The detail page switches between a live and a finished workshop while it shows: the chat panel follows that.
    partial void OnCurrentViewModelChanged(object? oldValue, object? newValue)
    {
        if (oldValue is WorkspaceDetailViewModel oldDetail)
        {
            oldDetail.PropertyChanged -= OnDetailChanged;
            oldDetail.IsShown = false;
        }

        if (newValue is WorkspaceDetailViewModel newDetail)
        {
            newDetail.PropertyChanged += OnDetailChanged;
            newDetail.IsShown = true;
        }
    }

    private void OnDetailChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WorkspaceDetailViewModel.IsFinished) or null)
        {
            OnPropertyChanged(nameof(IsChatPanelShown));
        }
    }

    // The 對話 page opened from another screen (the inbox's link of a chat) selects its rail item. The Issues page reads
    // its list every time it shows (refresh-trigger), and so does 總覽.
    partial void OnCurrentViewModelChanged(object? value)
    {
        if (value is IssuesViewModel issues)
        {
            _ = issues.ShowAsync();
        }

        if (value is OverviewViewModel overview)
        {
            _ = overview.ShowAsync();
        }

        if (_chats is not null)
        {
            _chats.IsShown = value is ChatsViewModel;
        }

        var chat = Chat;
        if (value is ChatsViewModel && !ReferenceEquals(SelectedNavigationItem, chat))
        {
            Follow(chat);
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

    private void OnHubChanged(HubState state)
    {
        var inbox = InboxBuilder.Build(state);
        Inbox.Count = inbox.Count;
        Inbox.AccessibleName = inbox.Count > 0 ? _localizer.Format("nav.inboxPending", inbox.Count) : Inbox.Title;
        ShowOverviewItem(state);
        ShowCounts(state);

        if (_awaitingLanding && inbox.IsReady)
        {
            _awaitingLanding = false;
            if (inbox.Count > 0)
            {
                Select(Inbox);
            }
        }
    }

    // The hub holds other repositories only while a group is open.
    private void ShowOverviewItem(HubState state)
    {
        if (state.Others.Count == 0)
        {
            // The page goes with its item: a group that closed leaves the repository's own pages.
            if (ReferenceEquals(SelectedNavigationItem, _overview))
            {
                Select(Item("NavWorkspaces"));
            }

            _items.Remove(_overview);
            return;
        }

        if (!_items.Contains(_overview))
        {
            _items.Insert(0, _overview);
        }
    }

    // count-scope: every number is the count of rows that wait (WorkRows). In a group 總覽 has the total of all repositories
    // and the chats' number is a part of it; without one the pages count their own.
    private void ShowCounts(HubState state)
    {
        var own = WorkRows.Of(state).Where(r => r.IsWaiting).ToList();
        var chats = own.Count(r => r.Kind == WorkRowKind.Chat);
        var isGroup = state.Others.Count > 0;
        if (isGroup)
        {
            var all = own.Count + state.Others.Keys.Sum(r => state.In(r) is { } other ? WorkRows.Of(other).Count(row => row.IsWaiting) : 0);
            Show(_overview, all, "nav.overviewPending", all > 0 ? _localizer.Format("nav.overviewTip", all) : "Ctrl+0");
            Show(Chat, chats, "nav.chatPending", _localizer.Format("nav.chatGroupTip", chats, FolderName(state.RepositoryPath), all));
        }
        else
        {
            Show(Chat, chats, "nav.chatPending", _localizer.Format("nav.chatTip", chats));
        }

        Chat.IsCountIncluded = isGroup;
        var workspaces = isGroup ? 0 : own.Count - chats;
        Show(Item("NavWorkspaces"), workspaces, "nav.workspacesPending", _localizer.Format("nav.workspacesTip", workspaces));

        void Show(NavigationItem item, int count, string nameKey, string toolTip)
        {
            item.Count = count;
            item.AccessibleName = count > 0 ? _localizer.Format(nameKey, count) : item.Title;
            item.ToolTipText = count > 0 || ReferenceEquals(item, _overview) ? toolTip : null;
        }
    }

    private static string FolderName(string? repository) => Path.GetFileName(Path.TrimEndingDirectorySeparator(repository ?? string.Empty));

    private NavigationItem Item(string automationId) => _items.Single(i => i.AutomationId == automationId);

    private void Select(NavigationItem item)
    {
        _selectingForLanding = true;
        try
        {
            SelectedNavigationItem = item;
        }
        finally
        {
            _selectingForLanding = false;
        }
    }
}
