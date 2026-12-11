using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>The shell: navigation rail, the current page, and the chat panel.</summary>
public partial class MainViewModel : ObservableObject
{
    public MainViewModel(INavigationService navigation, Localizer localizer, ChatPanelViewModel chatPanel)
    {
        Title = localizer.Get("app.title");
        ChatPanel = chatPanel;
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

    /// <summary>Called once when a repository is entered: the app lands on the workspace list (landing-and-refresh-ui).</summary>
    public void Start() => SelectedNavigationItem = NavigationItems[1];

    /// <summary>A click on a rail item, also the selected one: it shows that item's page again (from the detail page).</summary>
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

    partial void OnSelectedNavigationItemChanged(NavigationItem? value) => value?.Navigate();
}
