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

    // Landing decision: after Start, the first full read picks the page unless the developer already chose one.
    private bool _awaitingLanding;
    private bool _selectingForLanding;

    /// <param name="hub">The hub the rail's inbox count and the landing rule read; null shows no count.</param>
    /// <param name="notes">The Notes page; when given, the rail shows 筆記 after 對話 (notes-from-start).</param>
    public MainViewModel(
        INavigationService navigation,
        Localizer localizer,
        ChatPanelViewModel chatPanel,
        ForgeHub? hub = null,
        NotesViewModel? notes = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
        Title = localizer.Get("app.title");
        ChatPanel = chatPanel;
        NavigationItems =
        [
            new NavigationItem(localizer.Get("nav.inbox"), "Inbox", "NavInbox", () => navigation.NavigateTo<InboxViewModel>()),
            new NavigationItem(localizer.Get("nav.workspaces"), "FolderOutline", "NavWorkspaces", () => navigation.NavigateTo<WorkspacesViewModel>()),
            new NavigationItem(localizer.Get("nav.chat"), "MessageOutline", "NavChat", () => navigation.NavigateTo<ChatViewModel>()),
            .. notes is null
                ? Array.Empty<NavigationItem>()
                : [new NavigationItem(localizer.Get("nav.notes"), "NoteTextOutline", "NavNotes", () => navigation.NavigateTo<NotesViewModel>())],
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
    private object? _currentViewModel;

    [ObservableProperty]
    private NavigationItem? _selectedNavigationItem;

    private NavigationItem Inbox => NavigationItems[0];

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

        value?.Navigate();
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
