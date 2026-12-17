using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The 現在 card of a workspace whose agent the app started (entry-points decision).</summary>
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

        Assert.Equal("agent 等你允許：Bash", page.Now!.Text);
        Assert.True(page.Now.NeedsYou);
        Assert.Equal("到對話處理", page.Now.ActionText);
        Assert.Null(page.NowChatText);

        page.RunNowActionCommand.Execute(null);
        Assert.Equal([("w1", ChatFocus.Permission)], _chat.Shown);

        _h.Hub.Apply(new PermissionResolved("p", Now) { Answer = PermissionAnswer.AllowOnce });
        Assert.Equal("等你決定 1 項", page.Now!.Text);
    }

    [Fact]
    [Trait("AC", "now-card.app-session")]
    public void WorkingAppSession_IsNotCalledATerminal_WhateverTheListSays()
    {
        var page = OpenPage(AgentActivity.Waiting);

        StartTurn();

        Assert.Equal("agent 正在工作", page.Now!.Text);
        Assert.False(page.Now.NeedsYou);
        Assert.Equal("看對話", page.NowChatText);
        page.ShowNowChatCommand.Execute(null);
        Assert.Equal([("w1", ChatFocus.None)], _chat.Shown);
    }

    [Fact]
    [Trait("AC", "now-card.app-session")]
    public void Idle_AndATerminalAgentAtWork_AlsoLeadToTheConversation()
    {
        var idle = OpenPage();
        Assert.Equal("agent 閒置中，沒有等你的事", idle.Now!.Text);
        Assert.Equal("看對話", idle.NowChatText);

        var terminal = OpenPage(AgentActivity.Running);
        Assert.Equal("agent 正在工作（終端機）", terminal.Now!.Text);
        Assert.Equal("看對話", terminal.NowChatText);
    }

    [Fact]
    [Trait("AC", "now-card.app-session")]
    public void CardsWithTheirOwnAction_HaveNoConversationButton()
    {
        var page = OpenPage(openQuestion: true);

        Assert.Equal("到規格", page.Now!.ActionText);
        Assert.Null(page.NowChatText);

        _h.Read("w1", Req(), Verify());
        Assert.Equal("看對話", page.NowChatText);
    }
}
