using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>The shell: navigation rail, the current page, and the chat panel.</summary>
public partial class MainViewModel : ObservableObject
{
    /// <param name="hub">The hub the rail's inbox count and the landing rule read; null shows no count.</param>
    public MainViewModel(INavigationService navigation, Localizer localizer, ChatPanelViewModel chatPanel, ForgeHub? hub = null)
    {
        Title = localizer.Get("app.title");
        ChatPanel = chatPanel;
        Hub = hub;
        NavigationItems =
        [
            new NavigationItem(localizer.Get("nav.inbox"), "Inbox", "NavInbox", () => navigation.NavigateTo<InboxViewModel>()),
            new NavigationItem(localizer.Get("nav.workspaces"), "FolderOutline", "NavWorkspaces", () => navigation.NavigateTo<WorkspacesViewModel>()),
            new NavigationItem(localizer.Get("nav.chat"), "MessageOutline", "NavChat", () => navigation.NavigateTo<ChatViewModel>()),
        ];
    }

    public string Title { get; }

    public IReadOnlyList<NavigationItem> NavigationItems { get; }

    public ChatPanelViewModel ChatPanel { get; }

    [ObservableProperty]
    private object? _currentViewModel;

    [ObservableProperty]
    private NavigationItem? _selectedNavigationItem;

    // Stub: the rail count and the landing rule read the hub once they are built.
    private ForgeHub? Hub { get; }

    /// <summary>
    /// Called once when a repository is entered. Stub: the landing decision (the inbox while the first full read runs,
    /// then the workspace list when nothing waits, unless the developer chose a page) is not built yet.
    /// </summary>
    public void Start() => SelectedNavigationItem = NavigationItems[1];

    partial void OnSelectedNavigationItemChanged(NavigationItem? value) => value?.Navigate();
}
