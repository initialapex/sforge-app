using Sforge.App.Core;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// Every place that shows the state of an agent counts a wait for a background command as running, and the banner and the
/// conversation say who waits for which command (waiting-text decision).
/// </summary>
public sealed class BackgroundWaitScreensTests : IDisposable
{
    private static readonly RunningSubagent Implementer = new("a1", "sforge:implementer", "Fix it", Now) { WaitsFor = "Run the tests" };
    private static readonly RunningSubagent Verifier = new("a2", "sforge:verifier", "Verify two cases", Now.AddMinutes(1));
    private static readonly BackgroundCommand Build = new("b1", "Build the app", Now);

    private readonly ChatHarness _h = new();
    private readonly Localizer _localizer = new(AppLocale.TraditionalChinese);

    public void Dispose() => _h.Dispose();

    // Workspace A's lead ended its turn while the given work goes on.
    private void LeadIsIdle(RunningSubagent[] subagents, params BackgroundCommand[] commands)
    {
        _h.List(Ws(A, "a"), Ws(B, "b"));
        _h.Open(SA, A);
        _h.Say(SA, "go");
        _h.Chat(new SubagentsChanged(SA, subagents));
        _h.Chat(new BackgroundCommandsChanged(SA, commands));
        _h.EndTurn(SA);
    }

    private void Waits(bool lead) => LeadIsIdle(lead ? [] : [Implementer], lead ? [Build] : []);

    [Theory]
    [Trait("AC", "background-wait.all-screens")]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWorkspaceList_ShowsRunning(bool lead)
    {
        Waits(lead);
        var list = new WorkspacesViewModel(_h.Hub, new FakeWorkspaceSource(), _localizer, TimeProvider.System);

        var row = list.Groups.SelectMany(g => g.Rows).Single(r => r.Id == A);
        Assert.Equal(("running", "執行中"), (row.StateKey, row.StateText));
    }

    [Fact]
    [Trait("AC", "background-wait.all-screens")]
    public void AnOpenWorkspaceList_FollowsTheCommands()
    {
        LeadIsIdle([]);
        var list = new WorkspacesViewModel(_h.Hub, new FakeWorkspaceSource(), _localizer, TimeProvider.System);

        _h.Chat(new BackgroundCommandsChanged(SA, [Build]));
        Assert.Equal("running", list.Groups.SelectMany(g => g.Rows).Single(r => r.Id == A).StateKey);

        _h.Chat(new BackgroundCommandsChanged(SA, []));
        Assert.NotEqual("running", list.Groups.SelectMany(g => g.Rows).Single(r => r.Id == A).StateKey);
    }

    [Theory]
    [Trait("AC", "background-wait.all-screens")]
    [InlineData(false, "implementer 在等背景指令：Run the tests")]
    [InlineData(true, "agent 在等背景指令：Build the app")]
    public void TheConversation_SaysWhoWaits_AndStillSends(bool lead, string expected)
    {
        Waits(lead);
        _h.Panel.Show(A);

        Assert.Equal(("執行中", expected), (_h.Header.StateText, _h.Header.TypingText));
        Assert.True(_h.Panel.Box.IsEnabled);
        Assert.False(_h.Header.CanStop);
    }

    [Fact]
    [Trait("AC", "background-wait.all-screens")]
    public void SeveralWaits_NameTheFirst_AndCountTheOthers()
    {
        LeadIsIdle([Implementer], Build);
        _h.Panel.Show(A);

        Assert.Equal("implementer 在等背景指令：Run the tests（另 1 個）", _h.Header.TypingText);
    }

    [Fact]
    [Trait("AC", "background-wait.all-screens")]
    public void ASubagentThatWorks_ComesBeforeOneThatWaits()
    {
        LeadIsIdle([Implementer, Verifier]);
        _h.Panel.Show(A);

        Assert.StartsWith("subagent 正在工作：verifier - Verify two cases", _h.Header.TypingText, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("AC", "background-wait.all-screens")]
    [InlineData(false)]
    [InlineData(true)]
    public void TheChatList_ShowsRunning(bool lead)
    {
        Waits(lead);
        var chats = new ChatsViewModel(_h.Hub, _h.Conversations, _h.Sessions, new FakeClaudeTranscripts(), _localizer, _h.Time);

        Assert.Equal("執行中", Assert.Single(chats.Rows, r => r.AutomationId == "ChatRow-ws-" + A).StateText);
    }

    [Theory]
    [Trait("AC", "background-wait.all-screens")]
    [InlineData(false)]
    [InlineData(true)]
    public void ClosingTheApp_CountsTheWorkspace(bool lead)
    {
        Waits(lead);
        var files = new FakeFileSystem();
        var sforge = new FakeSforgeService();
        var recent = new RecentFolders(@"C:\data", files);
        var window = new AppWindowViewModel(
            new MainViewModel(new FakeNavigationService(), _localizer),
            () => new StartViewModel(recent, sforge, new FakeFolderPicker(), files, _localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), _localizer),
            recent,
            new FakeWorkspaceSource(),
            new AppOptions(@"C:\data", AppLocale.TraditionalChinese, null, null),
            _localizer,
            conversations: _h.Conversations,
            hub: _h.Hub);

        Assert.False(window.RequestClose());
        Assert.Equal("還有 1 個 agent 正在工作", window.CloseQuestion);
    }
}

/// <summary>The banner of the workspace's content while a background command is waited for.</summary>
public sealed class BackgroundWaitBannerTests
{
    private readonly DetailHarness _h = new();

    [Theory]
    [Trait("AC", "background-wait.all-screens")]
    [Trait("AC", "stage.says-what-waits")]
    [InlineData(false, false, "implementer 在等背景指令")]
    [InlineData(true, false, "背景指令 Build the app 執行中")]
    [InlineData(false, true, "2 個 agent 正在執行")]
    public void TheBanner_SaysWhoWaits(bool lead, bool another, string expected)
    {
        var at = DetailHarness.Now;
        _h.List(DetailHarness.Ws("w1", "implement"));
        _h.Read("w1", DetailHarness.Req(), DetailHarness.Verify());
        var page = _h.Create(chat: new FakeChatPanel());
        page.Open("w1");
        _h.Hub.Apply(new AgentSessionOpened(SA, "w1", "w1-lead", at));
        _h.Hub.Apply(new MessageSent(SA, "go", at));
        _h.Hub.Apply(new ChatEventReceived(new TurnCompleted(SA, "success", false, "ok", 0.1m, 0.1m), at));

        List<RunningSubagent> subagents = lead ? [] : [new("a1", "sforge:implementer", "Fix it", at) { WaitsFor = "Run the tests" }];
        if (another)
        {
            subagents.Add(new("a2", "sforge:verifier", "Verify two cases", at));
        }

        // As claude's stream says it: calls of the lead started them.
        foreach (var agent in subagents)
        {
            Started(agent.Id, "Agent", agent.Name, agent.Description, isCommand: false);
        }

        if (lead)
        {
            Started("b1", "Bash", "Bash", "Build the app", isCommand: true);
        }

        Chat(new SubagentsChanged(SA, subagents));
        Chat(new BackgroundCommandsChanged(SA, lead ? [new("b1", "Build the app", at)] : []));

        void Started(string id, string tool, string name, string task, bool isCommand)
        {
            Chat(new ToolCalled(SA, "call-" + id, tool, AgentTalk.Json(new { description = task, subagent_type = name, command = "x" })));
            Chat(new AgentTaskStarted(SA, id, "call-" + id, name, task, isCommand));
            Chat(new ToolResult(SA, "call-" + id, "Launched.", false) { Background = true });
        }

        void Chat(ChatEvent e) => _h.Hub.Apply(new ChatEventReceived(e, at));

        Assert.Equal((BannerState.Running, expected), (page.Banner!.State, _h.Stage(page).Text));
    }
}

/// <summary>No notice says that the agent stopped while a background command still runs.</summary>
public sealed class BackgroundWaitNoticeTests : IDisposable
{
    private readonly NoticeHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Theory]
    [Trait("AC", "background-wait.no-stop-notice")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStopIsTold_OnlyAMinuteAfterTheWorkEnded(bool lead)
    {
        await _h.StartSingleAsync(new Shop("a"));
        var session = _h.App.Agent(OneListHarness.A, "a");
        _h.App.Hub.Apply(new MessageSent(session, "go", OneListHarness.Now));
        Subagent(session, lead ? null : "Run the tests");
        Command(session, lead ? "Build the app" : null);
        _h.App.EndTurn(session);

        _h.App.Time.Advance(TimeSpan.FromMinutes(10));
        Assert.Empty(_h.Windows.Popped);

        Subagent(session, null);
        Command(session, null);
        _h.App.Hub.Apply(new MessageSent(session, "go on", OneListHarness.Now));
        _h.App.EndTurn(session);
        _h.App.Time.Advance(TimeSpan.FromSeconds(63));
        Assert.Equal("Title a", Assert.Single(_h.Windows.Popped).Title);
    }

    private void Subagent(Guid session, string? waitsFor) => _h.App.Hub.Apply(new ChatEventReceived(
        new SubagentsChanged(session, waitsFor is null ? [] : [new("a1", "sforge:implementer", "Fix it", OneListHarness.Now) { WaitsFor = waitsFor }]),
        OneListHarness.Now));

    private void Command(Guid session, string? description) => _h.App.Hub.Apply(new ChatEventReceived(
        new BackgroundCommandsChanged(session, description is null ? [] : [new("b1", description, OneListHarness.Now)]), OneListHarness.Now));
}
