using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>The shell: navigation rail with the inbox count, the current page, and the chat panel.</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly Localizer _localizer;
    private readonly ChatsViewModel? _chats;

    // Landing decision: after Start, the first full read picks the page unless the developer already chose one.
    private bool _awaitingLanding;
    private bool _selectingForLanding;

    /// <param name="hub">The hub the rail's inbox count and the landing rule read; null shows no count.</param>
    /// <param name="chats">The 對話 page that <see cref="NewChatCommand"/> (Ctrl+N) opens with a new draft.</param>
    public MainViewModel(INavigationService navigation, Localizer localizer, ChatPanelViewModel chatPanel, ForgeHub? hub = null, ChatsViewModel? chats = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
        _chats = chats;
        Title = localizer.Get("app.title");
        ChatPanel = chatPanel;
        NavigationItems =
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

    public IReadOnlyList<NavigationItem> NavigationItems { get; }

    public ChatPanelViewModel ChatPanel { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChatPanelShown))]
    [NotifyPropertyChangedFor(nameof(IsChatsPageShown))]
    [NotifyPropertyChangedFor(nameof(OtherPage))]
    private object? _currentViewModel;

    /// <summary>
    /// False on the 對話 page, whose middle is the same conversation (chat-page-layout), and on the detail page of a
    /// finished workshop, which has no chat (finished-design).
    /// </summary>
    public bool IsChatPanelShown => CurrentViewModel is not ChatsViewModel and not WorkspaceDetailViewModel { IsFinished: true };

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

    private NavigationItem Inbox => NavigationItems[0];

    private NavigationItem Chat => NavigationItems.Single(i => i.AutomationId == "NavChat");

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
        Select(NavigationItems[1]);
        _awaitingLanding = true;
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
        }

        if (newValue is WorkspaceDetailViewModel newDetail)
        {
            newDetail.PropertyChanged += OnDetailChanged;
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
    // its list every time it shows (refresh-trigger).
    partial void OnCurrentViewModelChanged(object? value)
    {
        if (value is IssuesViewModel issues)
        {
            _ = issues.ShowAsync();
        }

        if (_chats is not null)
        {
            _chats.IsShown = value is ChatsViewModel;
        }

        var chat = Chat;
        if (value is ChatsViewModel && !ReferenceEquals(SelectedNavigationItem, chat))
        {
            _followingPage = true;
            try
            {
                SelectedNavigationItem = chat;
            }
            finally
            {
                _followingPage = false;
            }
        }
    }

    private void OnHubChanged(HubState state)
    {
        var inbox = InboxBuilder.Build(state);
        Inbox.Count = inbox.Count;
        Inbox.AccessibleName = inbox.Count > 0 ? _localizer.Format("nav.inboxPending", inbox.Count) : Inbox.Title;

        if (_awaitingLanding && inbox.IsReady)
        {
            _awaitingLanding = false;
            if (inbox.Count > 0)
            {
                Select(Inbox);
            }
        }
    }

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
