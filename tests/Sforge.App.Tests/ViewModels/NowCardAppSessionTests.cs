using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The status banner of a workspace whose agent the app started (entry-points decision).</summary>
public sealed class NowCardAppSessionTests
{
    private static readonly Guid S = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");

    private readonly DetailHarness _h = new();
    private readonly FakeChatPanel _chat = new();

    private WorkspaceDetailViewModel OpenPage(AgentActivity activity = AgentActivity.Idle, bool openQuestion = false)
    {
        _h.List(Ws("w1", "implement", activity, activity == AgentActivity.Idle ? null : Now));
        _h.Read("w1", Req(open: openQuestion ? [Open("a")] : []), Verify());
        var page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.TraditionalChinese), _h.Time, _chat);
        page.Open("w1");
        return page;
    }

    private void StartTurn()
    {
        _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        _h.Hub.Apply(new MessageSent(S, "go", Now));
    }

    [Fact]
    [Trait("AC", "now-card.app-session")]
    public void WaitingPermission_ComesBeforeEveryOtherRule_AndGoesToItsCard()
    {
        var page = OpenPage(AgentActivity.Waiting, openQuestion: true);
        StartTurn();

        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(S, "p", "git push", PermissionRisk.Normal), Now));

        var stage = _h.Stage(page, _chat);
        Assert.Equal(("需要你", "lead 要執行指令，等你允許", "前往處理"), stage.Says);
        Assert.Equal(BannerState.Waiting, page.Banner!.State);
        var asked = 0;
        page.WaitCard.FocusRequested += (_, _) => asked++;
        stage.Go();
        Assert.Equal(1, asked);
        Assert.Empty(_chat.Shown);

        _h.Hub.Apply(new PermissionResolved("p", Now) { Answer = PermissionAnswer.AllowOnce });
        Assert.Equal(("需要你", "有 1 項等你決定", "前往回答"), stage.Says);
    }

    [Fact]
    [Trait("AC", "now-card.app-session")]
    public void WorkingAppSession_IsNotCalledATerminal_WhateverTheListSays()
    {
        var page = OpenPage(AgentActivity.Waiting);

        StartTurn();

        Assert.Equal(("進行中", "lead 接著處理中", null), _h.Stage(page, _chat).Says);
        Assert.Equal(BannerState.Running, page.Banner!.State);
        page.OpenLastLineCommand.Execute(null);
        Assert.Equal([("w1", ChatFocus.None)], _chat.Shown);
    }

    [Fact]
    [Trait("AC", "now-card.app-session")]
    // Without a session of the app there is no conversation to show (banner-design decision).
    public void Idle_AndATerminalAgentAtWork_WithoutAnAppSession_HaveNoButton()
    {
        var idle = OpenPage();
        Assert.Equal(("閒置", "沒有等你的事", null), _h.Stage(idle).Says);

        var terminal = OpenPage(AgentActivity.Running);
        Assert.Equal(("進行中", "agent 正在工作（終端機）", null), _h.Stage(terminal).Says);
    }

    [Fact]
    [Trait("AC", "now-card.app-session")]
    public void CardsWithTheirOwnAction_HaveNoConversationButton()
    {
        var page = OpenPage(openQuestion: true);
        _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));

        var stage = _h.Stage(page, _chat);
        Assert.Equal("前往回答", stage.Says.Go);

        _h.Read("w1", Req(), Verify());
        Assert.Null(stage.Says.Go);
    }
}
