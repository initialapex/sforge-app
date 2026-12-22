using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.InboxHub;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The rail's inbox count (rail-count) and where the shell lands (landing decision).</summary>
public sealed class ShellInboxTests : IDisposable
{
    private readonly FakeNavigationService _navigation = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly InboxHub _fixture = new();
    private readonly MainViewModel _shell;

    public ShellInboxTests()
    {
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        _shell = new MainViewModel(_navigation, localizer, new ChatPanelViewModel(_theme, localizer), _fixture.Hub);
    }

    public void Dispose() => _theme.Dispose();

    private NavigationItem Inbox => _shell.NavigationItems[0];

    private static readonly WorkspaceInfo Idle = Ws("20261211-idle", "implement", AgentActivity.Idle, null);

    // A first full read that finds the terminal wait of w3.
    private void ReadWithItems()
    {
        _fixture.List(W3);
        _fixture.Read(W3);
    }

    // A first full read that finds nothing for the developer.
    private void ReadNothing()
    {
        _fixture.List(Idle);
        _fixture.Read(Idle);
    }

    [Fact]
    [Trait("AC", "inbox.rail-count")]
    public void InboxItem_ShowsTheCount_AndItsNameSaysIt()
    {
        _fixture.Sections();

        Assert.Equal(9, Inbox.Count);
        Assert.True(Inbox.HasCount);
        Assert.Equal("收件匣，9 件待處理", Inbox.AccessibleName);
        Assert.Equal(["NavInbox", "NavWorkspaces"], _shell.NavigationItems.Where(i => i.HasCount).Select(i => i.AutomationId));
    }

    [Fact]
    [Trait("AC", "inbox.rail-count")]
    public void EverythingHandled_NoCount_AndThePlainName()
    {
        _fixture.Sections();

        _fixture.Hub.Apply(new PermissionResolved("p1", Now));
        _fixture.Hub.Apply(new PermissionResolved("p2", Now));
        _fixture.Hub.Apply(new AgentSessionOpened(S2, W2.Id, W2.Id + "-lead", Now));
        _fixture.List();

        Assert.Equal(0, Inbox.Count);
        Assert.False(Inbox.HasCount);
        Assert.Equal("收件匣", Inbox.AccessibleName);
    }

    [Fact]
    [Trait("AC", "inbox.landing")]
    public void Start_ShowsTheWorkspaceList_UntilTheFirstRead()
    {
        _fixture.OpenRepository();

        _shell.Start();

        Assert.Equal([typeof(WorkspacesViewModel)], _navigation.Requested);
        Assert.Same(_shell.NavigationItems[1], _shell.SelectedNavigationItem);
    }

    [Fact]
    [Trait("AC", "inbox.landing")]
    public void FirstReadWithItems_SwitchesToTheInbox()
    {
        _fixture.OpenRepository();
        _shell.Start();

        ReadWithItems();

        Assert.Equal([typeof(WorkspacesViewModel), typeof(InboxViewModel)], _navigation.Requested);
        Assert.Same(Inbox, _shell.SelectedNavigationItem);
    }

    [Fact]
    [Trait("AC", "inbox.landing")]
    public void FirstReadWithNothing_TheWorkspaceListStays()
    {
        _fixture.OpenRepository();
        _shell.Start();

        ReadNothing();

        Assert.Equal([typeof(WorkspacesViewModel)], _navigation.Requested);
        Assert.Same(_shell.NavigationItems[1], _shell.SelectedNavigationItem);
    }

    [Fact]
    [Trait("AC", "inbox.landing")]
    public void APageTheDeveloperChose_Stays()
    {
        _fixture.OpenRepository();
        _shell.Start();
        _shell.SelectedNavigationItem = _shell.NavigationItems.Single(i => i.AutomationId == "NavChat");

        ReadWithItems();

        Assert.Equal([typeof(WorkspacesViewModel), typeof(ChatsViewModel)], _navigation.Requested);
        Assert.Same(_shell.NavigationItems.Single(i => i.AutomationId == "NavChat"), _shell.SelectedNavigationItem);
    }

    [Fact]
    [Trait("AC", "inbox.landing")]
    public void LaterReads_NeverChangeThePage_AfterSwitchingToTheInbox()
    {
        _fixture.OpenRepository();
        _shell.Start();
        ReadWithItems();

        ReadNothing();

        Assert.Equal([typeof(WorkspacesViewModel), typeof(InboxViewModel)], _navigation.Requested);
        Assert.Same(Inbox, _shell.SelectedNavigationItem);
    }

    [Fact]
    [Trait("AC", "inbox.landing")]
    public void LaterReads_NeverChangeThePage_AfterStayingOnTheWorkspaceList()
    {
        _fixture.OpenRepository();
        _shell.Start();
        ReadNothing();

        ReadWithItems();

        Assert.Equal([typeof(WorkspacesViewModel)], _navigation.Requested);
        Assert.Same(_shell.NavigationItems[1], _shell.SelectedNavigationItem);
    }
}
