using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The row of the list and the detail page's status banner follow the app's own agent (one-status).</summary>
public sealed class AppAgentStateTests
{
    private static readonly Guid S = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Later = Now.AddMinutes(5);

    private readonly DetailHarness _h = new();
    private readonly FakeChatPanel _chat = new();
    private readonly WorkspacesViewModel _list;
    private readonly WorkspaceDetailViewModel _page;
    private readonly StageBeside _stage;

    public AppAgentStateTests()
    {
        _h.List(Ws("w1"), Ws("w2"));
        _h.Read("w1", Req(), Verify());
        var zh = new Localizer(AppLocale.TraditionalChinese);
        _list = new WorkspacesViewModel(_h.Hub, new FakeWorkspaceSource(), zh, _h.Time);
        _page = new WorkspaceDetailViewModel(_h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, zh, _h.Time, _chat);
        _page.Open("w1");
        _stage = _h.Stage(_page, _chat);
    }

    private WorkspaceRowViewModel Row => _list.Groups.SelectMany(g => g.Rows).Single(r => r.Id == "w1");

    private string Group => _list.Groups.Single(g => g.Rows.Any(r => r.Id == "w1")).Key;

    private void StartTurn()
    {
        _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        _h.Hub.Apply(new MessageSent(S, "go", Now));
    }

    private void AskPermission() => _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(S, "p", "git push", PermissionRisk.Normal), Now));

    private void Allow() => _h.Hub.Apply(new PermissionResolved("p", Now) { Answer = PermissionAnswer.AllowOnce });

    private void EndTurn(DateTimeOffset? at = null) =>
        _h.Hub.Apply(new ChatEventReceived(new TurnCompleted(S, "success", false, "ok", 0.1m, 0.1m), at ?? Now));

    private void Fail() => _h.Hub.Apply(new AgentSessionEnded(S, false, 1, "boom", Now));

    private void ListAgain(AgentActivity activity, DateTimeOffset? updated) => _h.List(Ws("w1", activity: activity, updated: updated), Ws("w2"));

    [Fact]
    [Trait("AC", "workspaces.app-agent")]
    public void Row_FollowsTheAppsAgent_WithoutANewList()
    {
        Assert.Equal(("idle", "閒置"), (Group, Row.StateText));

        StartTurn();
        Assert.Equal(("running", "running", "執行中"), (Group, Row.StateKey, Row.StateText));

        AskPermission();
        Assert.Equal(("waiting", "waiting", "等你"), (Group, Row.StateKey, Row.StateText));

        Allow();
        Assert.Equal(("running", "執行中"), (Group, Row.StateText));

        EndTurn();
        Assert.Equal(("paused", "停下來了"), (Group, Row.StateText));
    }

    // claude starts a queued message's turn by itself: no input of the developer comes before it.
    [Fact]
    [Trait("AC", "workspaces.app-agent")]
    public void Row_WorksAgain_WhenClaudeStartsAQueuedMessagesTurn()
    {
        StartTurn();
        EndTurn();

        _h.Hub.Apply(new ChatEventReceived(new SessionInitialized(S, S.ToString(), "haiku"), Now));

        Assert.Equal(("running", "執行中"), (Group, Row.StateText));
    }

    [Fact]
    [Trait("AC", "detail.app-agent")]
    [Trait("AC", "stage.says-what-waits")]
    public void Header_SaysTheSameAsTheRow()
    {
        void Both(BannerState state, string word, string key, string text)
        {
            Assert.Equal((state, word), (_page.Banner!.State, _stage.Says.State));
            Assert.Equal((key, text), (Row.StateKey, Row.StateText));
        }

        StartTurn();
        Both(BannerState.Running, "進行中", "running", "執行中");
        AskPermission();
        Both(BannerState.Waiting, "需要你", "waiting", "等你");
        Allow();
        EndTurn();
        Both(BannerState.Paused, "lead 停下來了", "paused", "停下來了");

        Fail();
        Assert.Equal((BannerState.Failed, "lead 異常結束"), (_page.Banner!.State, _stage.Says.State));
        Assert.Equal(("failed", "已停止（錯誤）"), (Row.StateKey, Row.StateText));
    }

    [Fact]
    [Trait("AC", "agent-state.both-agents")]
    [Trait("AC", "stage.says-what-waits")]
    public void TerminalAgentBesideAnIdleAppAgent_ShowsOnEveryPlace()
    {
        StartTurn();
        EndTurn();

        ListAgain(AgentActivity.Running, Later);
        Assert.Equal(("running", "執行中"), (Group, Row.StateText));
        Assert.Equal(("進行中", "agent 正在工作（終端機）", null), _stage.Says);

        ListAgain(AgentActivity.Waiting, Later);
        Assert.Equal(("waiting", "等你"), (Group, Row.StateText));
        Assert.Equal(("需要你", "agent 在終端機等你回覆，請回到終端機", null), _stage.Says);
    }

    [Fact]
    [Trait("AC", "now-card.failed")]
    [Trait("AC", "stage.says-what-waits")]
    public void FailedAgent_ComesBeforeAnOpenQuestion_AndLeadsToTheEndOfItsConversation()
    {
        _h.Read("w1", Req(open: [Open("a")]), Verify());
        StartTurn();

        Fail();

        Assert.Equal(("lead 異常結束", "結束代碼 1", "看原因"), _stage.Says);
        Assert.Equal(BannerState.Failed, _page.Banner!.State);
        _stage.Go();
        Assert.Equal([("w1", ChatFocus.End)], _chat.Shown);

        StartTurn();
        Assert.Equal(("需要你", "有 1 項等你決定", "前往回答"), _stage.Says);
    }

    [Fact]
    [Trait("AC", "now-card.failed")]
    [Trait("AC", "stage.says-what-waits")]
    public void FailedAgent_InEnglish()
    {
        var page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.English), _h.Time, _chat);
        page.Open("w1");
        var stage = _h.Stage(page, _chat, AppLocale.English);
        StartTurn();

        Fail();

        Assert.Equal(("The lead ended with an error", "exit code 1", "Show why"), stage.Says);
    }

    [Fact]
    [Trait("AC", "workspaces.terminal-mark")]
    public void OnlyTheAppsAgentRan_NoTerminalMark_AndItsOwnTime()
    {
        StartTurn();
        ListAgain(AgentActivity.Running, Now.AddSeconds(1));
        EndTurn(Now.AddMinutes(2));
        _h.Time.Advance(TimeSpan.FromMinutes(12));
        ListAgain(AgentActivity.Idle, Now.AddMinutes(1));

        Assert.False(Row.ShowTerminal);
        Assert.Equal("最後更新 10 分鐘前", Row.TimeText);
    }

    // A started claude's hooks write idle before its first message: that is not a terminal's agent.
    [Fact]
    [Trait("AC", "workspaces.terminal-mark")]
    public void StartedWithoutAMessage_HasNoTerminalMark()
    {
        _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));

        ListAgain(AgentActivity.Idle, Now.AddSeconds(2));

        Assert.False(Row.ShowTerminal);
    }

    [Fact]
    [Trait("AC", "workspaces.terminal-mark")]
    public void TerminalAgentAfterTheAppsAgent_HasTheMark_AndTheListsTime()
    {
        StartTurn();
        EndTurn();
        _h.Time.Advance(TimeSpan.FromMinutes(8));

        ListAgain(AgentActivity.Running, Later);

        Assert.True(Row.ShowTerminal);
        Assert.Equal("最後更新 3 分鐘前", Row.TimeText);
    }

    [Fact]
    [Trait("AC", "workspaces.terminal-mark")]
    public void AgentsWithoutAnAppSession_AreTheTerminals()
    {
        ListAgain(AgentActivity.Idle, Now);

        Assert.True(Row.ShowTerminal);
        Assert.Equal("最後更新 剛剛", Row.TimeText);
    }
}
