using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// A background subagent that runs while the workshop's agent itself is idle keeps the banner running and names it on
/// line 2 (decision 9a; banner-layout, subagent-text, terminal-sessions decisions).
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

    private void Subagents(params RunningSubagent[] running) =>
        _h.Hub.Apply(new ChatEventReceived(new SubagentsChanged(S, running), Now));

    [Fact]
    [Trait("AC", "subagent.app-banner")]
    public void SubagentsThatEnded_LeaveNoTrace()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Verifier);
        Subagents();

        Assert.Equal(BannerState.Paused, page.Banner!.State);
        Assert.Equal("14.1 Step 14.1", page.Banner.StepText);
    }

    [Fact]
    [Trait("AC", "subagent.app-banner")]
    public void AppSubagent_IsRunning_AndNamedOnLine2()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Verifier);

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Running, banner.State);
        Assert.Equal("執行中", banner.StateText);
        Assert.Equal("subagent 正在工作", banner.Text);
        Assert.Equal("verify", banner.Phase);
        Assert.Equal("subagent: verifier - Verify two cases", banner.StepText);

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
    public void AppSubagentEnds_BannerSaysThatTheAgentStopped()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Verifier);
        Subagents();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Paused, banner.State);
        Assert.Equal("agent 停下來了，沒有留下文字", banner.Text);
        Assert.Equal("14.1 Step 14.1", banner.StepText);
        Assert.Empty(WorkspaceStatus.Of(_h.Hub.State, _h.Hub.State.Workspaces.Single()).Subagents);
    }

    [Fact]
    [Trait("AC", "subagent.app-banner")]
    public void MainTurnRunning_ShowsTheAgentNotTheSubagent()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Verifier);
        _h.Hub.Apply(new MessageSent(S, "and also", Now));

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Running, banner.State);
        Assert.Equal("agent 正在工作", banner.Text);
        Assert.Equal("14.1 Step 14.1", banner.StepText);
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
    public void Several_NameTheOldest_AndCountTheOthers()
    {
        var page = OpenW1();
        AppTurnEnded();
        Subagents(Implementer, Verifier);

        Assert.Equal("subagent: verifier - Verify two cases (另 1 個)", page.Banner!.StepText);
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
        Assert.Equal("subagent 正在工作", banner.Text);
        Assert.Equal("subagent: verifier - Verify two cases", banner.StepText);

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
        Assert.Equal("14.1 Step 14.1", page.Banner.StepText);
    }
}
