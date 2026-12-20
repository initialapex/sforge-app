using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

public sealed class MainViewModelTests : IDisposable
{
    private readonly FakeNavigationService _navigation = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly MainViewModel _viewModel;

    public MainViewModelTests()
    {
        var localizer = new Localizer(AppLocale.English);
        _viewModel = new MainViewModel(_navigation, localizer, new ChatPanelViewModel(_theme, localizer));
    }

    public void Dispose() => _theme.Dispose();

    [Fact]
    [Trait("AC", "shell.navigation")]
    public void NavigationItems_AreInboxWorkspacesIssuesChatNotes()
    {
        Assert.Equal(["Inbox", "Workspaces", "Issues", "Chat", "Notes"], _viewModel.NavigationItems.Select(i => i.Title));
        Assert.Equal(["NavInbox", "NavWorkspaces", "NavIssues", "NavChat", "NavNotes"], _viewModel.NavigationItems.Select(i => i.AutomationId));
    }

    [Fact]
    [Trait("AC", "shell.landing")]
    public void Start_ShowsTheWorkspaceList()
    {
        _viewModel.Start();

        Assert.Equal([typeof(WorkspacesViewModel)], _navigation.Requested);
        Assert.Same(_viewModel.NavigationItems[1], _viewModel.SelectedNavigationItem);
        Assert.Equal(["Inbox", "Workspaces", "Issues", "Chat", "Notes"], _viewModel.NavigationItems.Select(i => i.Title));
    }

    [Fact]
    [Trait("AC", "shell.navigation")]
    public void SelectingAnItem_NavigatesToItsPage()
    {
        _viewModel.SelectedNavigationItem = _viewModel.NavigationItems[1];
        _viewModel.SelectedNavigationItem = _viewModel.NavigationItems[3];

        Assert.Equal([typeof(WorkspacesViewModel), typeof(ChatsViewModel)], _navigation.Requested);
    }

    [Fact]
    [Trait("AC", "shell.issues-nav")]
    public void Issues_IsUnderWorkspaces_WithoutACount_AndShowsTheIssuesPage()
    {
        var issues = _viewModel.NavigationItems[2];
        Assert.Equal(("Issues", "NavIssues", false), (issues.Title, issues.AutomationId, issues.HasCount));

        _viewModel.SelectedNavigationItem = issues;

        Assert.Equal([typeof(IssuesViewModel)], _navigation.Requested);
    }

    [Fact]
    [Trait("AC", "shell.issues-nav")]
    public void Issues_InChinese_IsIssues()
    {
        using var theme = new ThemeService(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        var main = new MainViewModel(new FakeNavigationService(), localizer, new ChatPanelViewModel(theme, localizer));

        Assert.Equal(["收件匣", "工作區", "Issues", "對話", "筆記"], main.NavigationItems.Select(i => i.Title));
    }
}
