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
        _viewModel = new MainViewModel(_navigation, localizer);
    }

    public void Dispose() => _theme.Dispose();

    [Fact]
    [Trait("AC", "shell.navigation")]
    public void NavigationItems_AreNewTaskWorkspacesChatNotes()
    {
        Assert.Equal(["New task", "Workspaces", "Chat", "Notes"], _viewModel.NavigationItems.Select(i => i.Title));
        Assert.Equal(["NewTaskButton", "NavWorkspaces", "NavChat", "NavNotes"], _viewModel.NavigationItems.Select(i => i.AutomationId));
    }

    [Fact]
    [Trait("AC", "shell.landing")]
    public void Start_ShowsTheStartPage()
    {
        _viewModel.Start();

        Assert.Equal([typeof(HomeViewModel)], _navigation.Requested);
        Assert.Same(_viewModel.NavigationItems[0], _viewModel.SelectedNavigationItem);
        Assert.Equal(["New task", "Workspaces", "Chat", "Notes"], _viewModel.NavigationItems.Select(i => i.Title));
    }

    [Fact]
    [Trait("AC", "shell.navigation")]
    public void SelectingAnItem_NavigatesToItsPage()
    {
        _viewModel.SelectedNavigationItem = _viewModel.NavigationItems[1];
        _viewModel.SelectedNavigationItem = _viewModel.NavigationItems[2];

        Assert.Equal([typeof(WorkspacesViewModel), typeof(ChatsViewModel)], _navigation.Requested);
    }

    [Fact]
    [Trait("AC", "shell.issues-nav")]
    public void NavigationItems_InChinese()
    {
        using var theme = new ThemeService(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        var main = new MainViewModel(new FakeNavigationService(), localizer);

        Assert.Equal(["新工作", "工作區", "對話", "筆記"], main.NavigationItems.Select(i => i.Title));
    }
}
