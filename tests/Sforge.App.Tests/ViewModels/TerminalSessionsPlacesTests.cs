using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The row, the status banner and the inbox with a terminal's agent beside the app's, from a list that names the sessions.</summary>
public sealed class TerminalSessionsPlacesTests
{
    private const string Terminal = "9ea63db2-0000-0000-0000-000000000000";
    private static readonly Guid S = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");

    private readonly DetailHarness _h = new();
    private readonly WorkspacesViewModel _list;
    private readonly WorkspaceDetailViewModel _page;
    private readonly InboxViewModel _inbox;

    public TerminalSessionsPlacesTests()
    {
        _h.List(Ws("w1"));
        _h.Read("w1", Req(), Verify());
        var zh = new Localizer(AppLocale.TraditionalChinese);
        _list = new WorkspacesViewModel(_h.Hub, new FakeWorkspaceSource(), zh, _h.Time);
        _page = new WorkspaceDetailViewModel(_h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, zh, _h.Time, new FakeChatPanel());
        _inbox = new InboxViewModel(
            _h.Hub, new FakeAgentSessions(), new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(), zh, _h.Time);
        _page.Open("w1");
        _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        _h.Hub.Apply(new MessageSent(S, "go", Now));
    }

    private WorkspaceRowViewModel Row => _list.Groups.SelectMany(g => g.Rows).Single();

    private IEnumerable<TerminalItemViewModel> Waits => _inbox.Sections.SelectMany(s => s.Items).OfType<TerminalItemViewModel>();

    // The merged state and time are the CLI's: the newest time is the app's own session's.
    private void ListTerminal(AgentActivity terminal, AgentActivity own) =>
        _h.List(Ws("w1", activity: terminal, updated: _h.Time.GetUtcNow()) with
        {
            Sessions = new ListedSessions(
            [
                new(S.ToString(), own, _h.Time.GetUtcNow()),
                new(Terminal, terminal, Now.AddMinutes(2)),
            ]),
        });

    private void EndTurn() =>
        _h.Hub.Apply(new ChatEventReceived(new TurnCompleted(S, "success", false, "ok", 0.1m, 0.1m), _h.Time.GetUtcNow()));

    [Fact]
    [Trait("AC", "agent-state.terminal-sessions")]
    public void TerminalsWait_StaysOnEveryPlace_AfterATurnOfTheAppsAgent()
    {
        _h.Time.Advance(TimeSpan.FromMinutes(10));
        EndTurn();

        ListTerminal(AgentActivity.Waiting, AgentActivity.Idle);

        Assert.Equal(("waiting", "等你", true, "最後更新 8 分鐘前"), (_list.Groups.Single().Key, Row.StateText, Row.ShowTerminal, Row.TimeText));
        Assert.Equal("等你", _page.Banner!.StateText);
        Assert.Equal("agent 在終端機等你回覆，請回到終端機", _page.Banner!.Text);
        Assert.Equal("最後更新 8 分鐘前", Assert.Single(Waits).TimeText);
    }

    [Fact]
    [Trait("AC", "agent-state.terminal-sessions")]
    public void TerminalsWork_StaysOnEveryPlace_AfterATurnOfTheAppsAgent()
    {
        _h.Time.Advance(TimeSpan.FromMinutes(10));
        EndTurn();

        ListTerminal(AgentActivity.Running, AgentActivity.Idle);

        Assert.Equal(("running", "執行中", true, "最後更新 8 分鐘前"), (_list.Groups.Single().Key, Row.StateText, Row.ShowTerminal, Row.TimeText));
        Assert.Equal("執行中", _page.Banner!.StateText);
        Assert.Equal("agent 正在工作（終端機）", _page.Banner!.Text);
        Assert.Empty(Waits);
    }

    [Fact]
    [Trait("AC", "agent-state.both-active")]
    public void TerminalWaitsWhileTheAppsAgentWorks_ThenTheAppsAgentWaitsToo()
    {
        ListTerminal(AgentActivity.Waiting, AgentActivity.Running);

        Assert.Equal(("waiting", "等你", true), (_list.Groups.Single().Key, Row.StateText, Row.ShowTerminal));
        Assert.Equal("等你", _page.Banner!.StateText);
        Assert.Equal("agent 在終端機等你回覆，請回到終端機", _page.Banner!.Text);
        Assert.Single(Waits);

        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(S, "p", "git push", PermissionRisk.Normal), Now));

        Assert.Equal(("等你", false), (Row.StateText, Row.ShowTerminal));
        Assert.Equal("agent 等你允許：Bash", _page.Banner!.Text);
    }
}
