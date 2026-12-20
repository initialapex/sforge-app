using Sforge.App.Core;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The agents of the group's other repositories count and get their answers like those of the current one.</summary>
public sealed class GroupAgentsTests : IDisposable
{
    private const string A = @"C:\work\a";
    private const string B = @"C:\work\b";
    private static readonly Guid S1 = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");
    private static readonly Guid S2 = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222");

    private readonly ForgeHub _hub = new(null);
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());

    public GroupAgentsTests()
    {
        _hub.Apply(new GroupOpened([A, B], Now));
        _hub.Apply(new RepositoryOpened(A, Now));
        _hub.Apply(new WorkspacesListed([Ws("w", "pr")], Now));
        _hub.Apply(new RepositoryRead(B, [Ws("w", "pr")], true, Now, null, new Dictionary<string, WorkspaceDetail>(), [], Now));
        _hub.Apply(new AgentSessionOpened(S1, "w", "w-lead", Now) { Repository = A });
        _hub.Apply(new AgentSessionOpened(S2, "w", "w-lead", Now) { Repository = B });
    }

    public void Dispose() => _theme.Dispose();

    [Fact]
    public void Closing_CountsTheAgentsOfEveryRepository_AlsoInWorkspacesOfTheSameId()
    {
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        var files = new FakeFileSystem();
        var sforge = new FakeSforgeService();
        var recent = new RecentFolders(@"C:\data", files);
        var window = new AppWindowViewModel(
            new MainViewModel(new FakeNavigationService(), localizer, new ChatPanelViewModel(_theme, localizer)),
            () => new StartViewModel(recent, sforge, new FakeFolderPicker(), files, localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), localizer),
            recent,
            new FakeWorkspaceSource(),
            new AppOptions(@"C:\data", AppLocale.TraditionalChinese),
            localizer,
            hub: _hub);
        _hub.Apply(new MessageSent(S1, "go", Now));
        _hub.Apply(new MessageSent(S2, "go", Now));

        Assert.False(window.RequestClose());

        Assert.Equal("還有 2 個 agent 正在工作", window.CloseQuestion);
    }

    [Fact]
    public void AMergeInAnotherRepository_AnswersItsPrCard_AndNotTheOneOfTheSameIdHere()
    {
        var sessions = new FakeAgentSessions();
        using var answerer = new MergeAnswerer(_hub, sessions, run => run());
        _hub.Apply(new PermissionRequested(MergeAnswererTests.PrCardAsk(S1, "here"), Now));
        _hub.Apply(new PermissionRequested(MergeAnswererTests.PrCardAsk(S2, "there"), Now));

        _hub.Apply(new RepositoryRead(B, [Ws("w", "pr")], true, Now, null, new Dictionary<string, WorkspaceDetail>(), ["w"], Now));

        Assert.Equal(["there"], sessions.Answers.Select(a => a.RequestId));
    }
}
