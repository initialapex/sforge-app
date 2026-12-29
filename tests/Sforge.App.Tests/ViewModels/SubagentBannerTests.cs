using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// A background subagent that runs while the workshop's agent itself is idle keeps the banner running
/// (decision 9a; banner-layout, terminal-sessions decisions).
/// </summary>
public sealed class SubagentBannerTests
{
    private static readonly Guid S = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");
    private const string TerminalId = "7e5a0000-1111-2222-3333-444455556666";

    private static readonly RunningSubagent Verifier = new("a1", "sforge:verifier", "Verify two cases", Now.AddMinutes(-3));
    private static readonly RunningSubagent Implementer = new("a2", "sforge:implementer", "Implement the banner", Now.AddMinutes(-1));

    private static readonly StepView[] DoingSteps = [Step("13", "done"), Step("14", "todo"), Step("14.1", "doing"), Step("15", "todo")];

    private readonly DetailHarness _h = new();
    private readonly FakeChatPanel _chat = new();
    private RunningSubagent[] _running = [];

    private WorkspaceDetailViewModel OpenW1(WorkspaceInfo? workspace = null)
    {
        _h.List(workspace ?? Ws("w1", "verify"));
        _h.Read("w1", Req(steps: DoingSteps, next: "14.1"), Verify());
        var page = _h.Create(chat: _chat);
        page.Open("w1");
        return page;
    }

    // The app's agent ran one turn and ended it; claude keeps running for its subagents.
    private void AppTurnEnded()
    {
        _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        _h.Hub.Apply(new MessageSent(S, "verify", Now));
        _h.Hub.Apply(new ChatEventReceived(new TurnCompleted(S, "success", false, "ok", 0.1m, 0.1m), Now));
    }

    // What claude's stream says of the background agents that run now: a new one was started by a call of the lead.
    private void Subagents(params RunningSubagent[] running)
    {
        foreach (var agent in running.Except(_running))
        {
            var input = AgentTalk.Json(new { description = agent.Description, subagent_type = agent.Name, prompt = "Do it" });
            Chat(new ToolCalled(S, "call-" + agent.Id, "Agent", input));
            Chat(new AgentTaskStarted(S, agent.Id, "call-" + agent.Id, agent.Name, agent.Description, false));
            Chat(new ToolResult(S, "call-" + agent.Id, "Launched.", false) { Background = true });
        }

        foreach (var agent in _running.Except(running))
        {
            Chat(new AgentTaskEnded(S, agent.Id, "completed"));
        }

        _running = running;
        Chat(new SubagentsChanged(S, running));
    }

    private void Chat(ChatEvent e) => _h.Hub.Apply(new ChatEventReceived(e, Now));

    [Fact]
    [Trait("AC", "subagent.app-banner")]
    public void SubagentsThatEnded_LeaveNoTrace()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Verifier);
        Subagents();

        Assert.Equal(BannerState.Paused, page.Banner!.State);
    }

    [Fact]
    [Trait("AC", "subagent.app-banner")]
    [Trait("AC", "stage.says-what-waits")]
    public void AppSubagent_IsRunning()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Verifier);

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Running, banner.State);
        Assert.Equal(("進行中", "verifier 正在Verify two cases", null), _h.Stage(page, _chat).Says);

        var status = WorkspaceStatus.Of(_h.Hub.State, _h.Hub.State.Workspaces.Single());
        Assert.Equal(SessionActivity.Working, status.Activity);
        Assert.False(status.IsTerminal);
        Assert.Equal([Verifier], status.Subagents);
    }

    [Fact]
    [Trait("AC", "subagent.app-banner")]
    public void AppSubagent_CurrentProgressRowSaysInProgress()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Verifier);

        var current = Assert.Single(page.Progress, l => l.IsCurrent);
        Assert.Equal("14.1", current.Id);
        Assert.Equal("進行中", current.StateText);
    }

    [Fact]
    [Trait("AC", "subagent.app-banner")]
    [Trait("AC", "stage.says-what-waits")]
    public void AppSubagentEnds_BannerSaysThatTheAgentStopped()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Verifier);
        Subagents();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Paused, banner.State);
        
        // claude wakes the lead in a moment; when it does not, it has stopped.
        _h.Time.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal(("lead 停下來了", "沒有留下文字", null), _h.Stage(page, _chat).Says);
        Assert.Empty(WorkspaceStatus.Of(_h.Hub.State, _h.Hub.State.Workspaces.Single()).Subagents);
    }

    [Fact]
    [Trait("AC", "subagent.app-banner")]
    public void MainTurnRunning_BesideASubagent_IsRunning()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Verifier);
        _h.Hub.Apply(new MessageSent(S, "and also", Now));

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Running, banner.State);
        Assert.Equal(("進行中", "verifier 正在Verify two cases", null), _h.Stage(page, _chat).Says);
    }

    [Fact]
    [Trait("AC", "subagent.app-banner")]
    public void ClaudeEnds_ItsSubagentsEndWithIt()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Verifier);
        _h.Hub.Apply(new AgentSessionEnded(S, true, 0, string.Empty, Now));

        Assert.NotEqual(BannerState.Running, page.Banner!.State);
        Assert.Empty(_h.Hub.State.Transcripts[S].Subagents);
    }

    [Fact]
    [Trait("AC", "subagent.several")]
    [Trait("AC", "stage.says-what-waits")]
    public void Several_AreOneMessage()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Implementer, Verifier);

        Assert.Equal((BannerState.Running, "2 個 agent 正在執行"), (page.Banner!.State, _h.Stage(page, _chat).Text));
    }

    [Fact]
    [Trait("AC", "subagent.terminal-banner")]
    public void TerminalSubagent_WhileTheTerminalIsIdle_IsRunning()
    {
        var terminal = Ws("w1", "verify", AgentActivity.Idle, Now.AddMinutes(-2)) with
        {
            Sessions = new ListedSessions([new ListedSession(TerminalId, AgentActivity.Idle, Now.AddMinutes(-2))]),
        };
        var page = OpenW1(terminal);
        _h.Hub.Apply(new TerminalSubagentsRead(TerminalId, [Verifier], Now));

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Running, banner.State);
        Assert.Equal(("進行中", "agent 正在工作（終端機）", null), _h.Stage(page, _chat).Says);

        var status = WorkspaceStatus.Of(_h.Hub.State, _h.Hub.State.Workspaces.Single());
        Assert.Equal(SessionActivity.Working, status.Activity);
        Assert.True(status.IsTerminal);
        Assert.Equal([Verifier], status.Subagents);
    }

    [Fact]
    [Trait("AC", "subagent.terminal-banner")]
    public void TerminalSubagentEnds_IdleAgain()
    {
        var terminal = Ws("w1", "verify", AgentActivity.Idle, Now.AddMinutes(-2)) with
        {
            Sessions = new ListedSessions([new ListedSession(TerminalId, AgentActivity.Idle, Now.AddMinutes(-2))]),
        };
        var page = OpenW1(terminal);
        _h.Hub.Apply(new TerminalSubagentsRead(TerminalId, [Verifier], Now));
        _h.Hub.Apply(new TerminalSubagentsRead(TerminalId, [], Now));

        Assert.Equal(BannerState.Idle, page.Banner!.State);
    }
}
