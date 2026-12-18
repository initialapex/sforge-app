using Sforge.App.Core;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// Every place that shows a workspace's state counts a running subagent as running, while the chat box still sends
/// (other-screens decision).
/// </summary>
public sealed class SubagentScreensTests : IDisposable
{
    private static readonly RunningSubagent Verifier = new("a1", "sforge:verifier", "Verify two cases", Now);

    private readonly ChatHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeConversations _conversations = new();

    public void Dispose()
    {
        _h.Dispose();
        _theme.Dispose();
    }

    // Workspace A's agent ended its turn while one subagent runs.
    private void SubagentRunsInA()
    {
        _h.List(Ws(A, "a"), Ws(B, "b"));
        _h.Open(SA, A);
        _h.Say(SA, "go");
        _h.EndTurn(SA);
        _h.Chat(new SubagentsChanged(SA, [Verifier]));
    }

    [Fact]
    [Trait("AC", "subagent.other-screens")]
    public void WorkspaceRow_ShowsRunning()
    {
        SubagentRunsInA();
        var list = new WorkspacesViewModel(_h.Hub, new FakeWorkspaceSource(), new Localizer(AppLocale.TraditionalChinese), TimeProvider.System);

        var row = list.Groups.SelectMany(g => g.Rows).Single(r => r.Id == A);
        Assert.Equal(("running", "執行中"), (row.StateKey, row.StateText));
    }

    [Fact]
    [Trait("AC", "subagent.other-screens")]
    public void ChatHeader_ShowsRunning_ButTheComposerSendsAsWhenIdle()
    {
        SubagentRunsInA();
        _h.Panel.Show(A);

        Assert.Equal("執行中", _h.Header.StateText);
        Assert.True(_h.Header.Composer!.IsEnabled);
        Assert.Equal("給 lead 的訊息", _h.Header.Composer.Placeholder);
        Assert.Equal("送出", _h.Header.Composer.ButtonText);
        Assert.False(_h.Header.CanStop);
    }

    [Fact]
    [Trait("AC", "subagent.other-screens")]
    public void CloseApp_CountsTheSubagentsWorkspace()
    {
        SubagentRunsInA();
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
            new AppOptions(@"C:\data", AppLocale.TraditionalChinese, null, null),
            localizer,
            conversations: _conversations,
            hub: _h.Hub);

        Assert.False(window.RequestClose());
        Assert.Equal("還有 1 個 agent 正在工作", window.CloseQuestion);
    }
}
