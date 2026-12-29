using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The detail page, its cards and 放棄 of workspace w1 while the app's chat of w2 is in it (visiting-agent-link).</summary>
public sealed class VisitingChatDetailTests
{
    private static readonly Guid Visitor = Guid.Parse("c4a70000-0000-4000-8000-000000000001");
    private static readonly Guid Own = Guid.Parse("0a200000-0000-4000-8000-000000000001");

    private readonly DetailHarness _h = new();
    private readonly FakeSessionChatPanel _chat = new();

    private void Visit(AgentActivity activity, params OpenView[] open)
    {
        _h.List(Ws("w1"), Ws("w2"));
        _h.Hub.Apply(new AgentSessionOpened(Visitor, "w2", "chat-1", Now) { IsChat = true, WorkingDirectory = Repo });
        _h.Hub.Apply(new MessageSent(Visitor, "go", Now));
        if (activity == AgentActivity.Waiting)
        {
            _h.Hub.Apply(new PermissionRequested(
                new PermissionAsked(Visitor, "p", "Write", "t", default, PermissionRisk.Normal, [], null), Now));
        }

        var listed = new ListedSession(Visitor.ToString(), activity, Now.AddMinutes(1));
        _h.List(Ws("w1", activity: activity, updated: listed.UpdatedAt) with { Sessions = new ListedSessions([listed]) }, Ws("w2"));
        _h.Read("w1", Req(open: open), Verify());
    }

    private WorkspaceDetailViewModel OpenPage()
    {
        var page = _h.Create(chat: _chat);
        page.Open("w1");
        return page;
    }

    [Fact]
    [Trait("AC", "stage.go-targets")]
    [Trait("AC", "stage.says-what-waits")]
    public void AVisitingChatThatWaits_IsNamedInTheBanner_WhoseButtonOpensIt()
    {
        Visit(AgentActivity.Waiting);
        using var theme = new ThemeService(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
        var panel = PanelOf(theme);
        var page = _h.Create(chat: panel);
        page.Open("w1");
        var stage = _h.Stage(page, panel);

        Assert.Equal(BannerState.Waiting, page.Banner!.State);
        Assert.Equal(("需要你", "app 的另一個對話在這個工作區等你回覆", "前往處理"), stage.Says);
        stage.Go();

        // The visiting chat is the conversation of w2.
        Assert.Equal("w2", panel.WorkspaceId);
    }

    // The workspace has a conversation of its own, which is idle: what waits is the other one.
    [Fact]
    [Trait("AC", "stage.go-visitor-beside-own")]
    public void AVisitingChatThatWaits_IsOpenedByTheButton_AlsoBesideAnOwnConversation()
    {
        Visit(AgentActivity.Waiting);
        _h.Hub.Apply(new AgentSessionOpened(Own, "w1", "w1-lead", Now));
        var right = new RightSide();
        using var theme = new ThemeService(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
        var panel = PanelOf(theme, right);
        var page = _h.Create(chat: panel);
        page.Open("w1");
        var stage = _h.Stage(page, panel);

        Assert.Equal(("需要你", "app 的另一個對話在這個工作區等你回覆", "前往處理"), stage.Says);
        stage.Go();

        // The right side stays with the visited workspace.
        Assert.Equal("w2", panel.WorkspaceId);
        Assert.Equal((RightSideKind.Chat, "w1"), (right.Kind, right.Address?.WorkspaceId));
    }

    [Fact]
    [Trait("AC", "detail.last-line-opens")]
    public void TheLastLineOfAVisitingChat_OpensThatChat()
    {
        Visit(AgentActivity.Running);
        var page = OpenPage();

        page.OpenLastLineCommand.Execute(null);

        Assert.Equal([Visitor], _chat.ShownSessions);
        Assert.Empty(_chat.Shown);
    }

    private ChatPanelViewModel PanelOf(ThemeService theme, RightSide? right = null) =>
        new(theme, new Localizer(AppLocale.TraditionalChinese), _h.Hub, new FakeConversations(), _h.Sessions, new FakeLinkOpener(), _h.Time, right: right);

    // 對話 opens the visiting chat; 啟動 lead must still lead to where this workspace's own lead starts.
    [Fact]
    public void StartLead_ShowsTheWorkspacesOwnConversation_NotTheVisitingChats()
    {
        Visit(AgentActivity.Running);
        using var theme = new ThemeService(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
        var panel = PanelOf(theme);
        var page = _h.Create(chat: panel);
        page.Open("w1");
        panel.Show("w1");
        Assert.Equal("w2", panel.WorkspaceId);

        page.Review.StartSessionCommand.Execute(null);

        Assert.Equal("w1", panel.WorkspaceId);
    }

    [Theory]
    [InlineData(AgentActivity.Running, "app 的另一個對話正在這個工作區工作。")]
    [InlineData(AgentActivity.Waiting, "app 的另一個對話正在這個工作區等你回覆。")]
    public async Task Abandon_WarnsOfTheVisitingChat_WithoutATerminal(AgentActivity activity, string warning)
    {
        Visit(activity);
        _h.Abandoner.PreviewResult = new AbandonPreviewResult(new AbandonPreview([], 0), null);
        var dialog = _h.Dialog("w1");

        await dialog.ReadAsync();

        Assert.StartsWith(warning, dialog.TerminalWarningText, StringComparison.Ordinal);
        Assert.DoesNotContain("終端機", dialog.TerminalWarningText, StringComparison.Ordinal);
    }

    // The own session stopped, so a message would start it beside the visiting chat. The list's one state is the chat's.
    [Fact]
    public async Task SendingAnswers_AsksFirst_AndNamesTheVisitingChat()
    {
        Visit(AgentActivity.Running, Open("a"));
        _h.Hub.Apply(new AgentSessionOpened(Own, "w1", "w1-lead", Now));
        _h.Hub.Apply(new AgentSessionEnded(Own, true, 0, null, Now));
        var page = OpenPage();
        page.OpenGroup!.Cards[0].Options[0].IsSelected = true;

        await page.Review.ConfirmSubmitCommand.ExecuteAsync(null);

        Assert.True(page.Review.IsConfirming);
        Assert.Equal("app 的另一個對話正在這個工作區工作，仍要再啟動一個？", page.Review.ConfirmText);
    }
}
