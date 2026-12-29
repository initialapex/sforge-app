using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The app stops a claude that has been idle for the limit, and the next message goes on with the conversation.</summary>
public sealed class IdleStopTests : IDisposable
{
    private const string OwnModel = "claude-haiku-5-5";

    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(30);

    private readonly FakeTimeProvider _time = new(Now);
    private readonly ForgeHub _hub = new(null);
    private readonly FakePermissionEvents _permissions = new();
    private readonly FakePermissionModeStore _modes = new();
    private readonly List<StoppableClaude> _claudes = [];
    private readonly AgentSessions _agents;
    private readonly IConversations _chats;
    private IdleStopper? _stopper;

    public IdleStopTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("w1"), Ws("w2")], Now));
        _agents = new AgentSessions(_hub, Create, _permissions, _time, modes: _modes);
        _chats = _agents;
        _chats.Use(@"C:\tools\sforge.exe");
    }

    public void Dispose() => _stopper?.Dispose();

    private StoppableClaude Create(ClaudeSessionSpec spec)
    {
        var claude = new StoppableClaude(spec);
        _claudes.Add(claude);
        return claude;
    }

    private void Watch(TimeSpan? limit) => _stopper = new IdleStopper(_agents, limit, _time);

    private void Pass(double minutes) => _time.Advance(TimeSpan.FromMinutes(minutes));

    private AgentSessionInfo Session(Guid id) => _hub.State.Sessions.Single(s => s.SessionId == id);

    private async Task<StoppableClaude> AnsweredChat(string text = "one")
    {
        await _chats.StartChatAsync(text);
        _claudes[^1].Answer();
        return _claudes[^1];
    }

    private async Task<StoppableClaude> AnsweredLead(string workspace = "w1")
    {
        Assert.True(await _chats.SendAsync(workspace, "one"));
        _claudes[^1].Answer();
        return _claudes[^1];
    }

    // ---- idle-stop.after-limit ----

    [Fact]
    [Trait("AC", "idle-stop.after-limit")]
    public async Task AfterTheLimit_IdleClaudesStop_AndAYoungerOneStays()
    {
        Watch(Limit);
        var lead = await AnsweredLead();
        var chat = await AnsweredChat();
        Pass(10);
        var younger = await AnsweredLead("w2");

        Pass(19);
        Assert.Equal([0, 0, 0], _claudes.Select(c => c.Stops));

        Pass(1);
        Assert.Equal((1, 1, 0), (lead.Stops, chat.Stops, younger.Stops));

        Pass(10);
        Assert.Equal(1, younger.Stops);
    }

    [Fact]
    [Trait("AC", "idle-stop.after-limit")]
    public async Task TheNextMessage_ResumesTheConversation_WithOneClaude()
    {
        Watch(Limit);
        var lead = await AnsweredLead();
        var chat = await AnsweredChat();
        Pass(31);

        Assert.True(await _chats.SendAsync("w1", "two"));
        Assert.True(await _chats.SendToSessionAsync(chat.SessionId, "three"));

        Assert.Equal(4, _claudes.Count);
        Assert.Equal((true, lead.SessionId.ToString()), (_claudes[2].Spec.Resume, _claudes[2].Spec.ResumeId));
        Assert.Equal((true, chat.SessionId.ToString()), (_claudes[3].Spec.Resume, _claudes[3].Spec.ResumeId));
        Assert.Equal(["two"], _claudes[2].Sent);
        Assert.Equal(["three"], _claudes[3].Sent);
        Assert.False(Session(lead.SessionId).IsAsleep);
    }

    // ---- idle-stop.never-while-busy ----

    public static TheoryData<string> Busy => ["turn", "subagent", "command", "permission", "refused"];

    [Theory]
    [Trait("AC", "idle-stop.never-while-busy")]
    [MemberData(nameof(Busy))]
    public async Task WorkOrAWaitingPrompt_KeepsTheClaude_UntilTheLimitAfterItIsOver(string kind)
    {
        Watch(Limit);
        var claude = await AnsweredLead();
        var id = claude.SessionId;
        switch (kind)
        {
            case "turn":
                await _chats.SendAsync("w1", "two");
                break;
            case "subagent":
                claude.Raise(new SubagentsChanged(id, [new RunningSubagent("t1", "general-purpose", "look", Now)]));
                break;
            case "command":
                claude.Raise(new BackgroundCommandsChanged(id, [new BackgroundCommand("c1", "watch the log", Now)]));
                break;
            case "permission":
                _permissions.Ask(Ask(id, "p1", "mkdir a", PermissionRisk.Normal));
                break;
            default:
                _permissions.Ask(Ask(id, "p1", "mkdir a", PermissionRisk.Normal));
                _hub.Apply(new PermissionResolved("p1", _time.GetUtcNow()) { Refused = true });
                Assert.Single(_hub.State.Refused);
                break;
        }

        Pass(300);
        Assert.Equal(0, claude.Stops);

        switch (kind)
        {
            case "turn":
                claude.Answer();
                break;
            case "subagent":
                claude.Raise(new SubagentsChanged(id, []));
                break;
            case "command":
                claude.Raise(new BackgroundCommandsChanged(id, []));
                break;
            case "permission":
                _agents.AnswerPermission("p1", PermissionAnswer.AllowOnce);
                break;
            default:
                // Closing the card is no activity of the agent: its idle time is over long ago.
                _hub.Apply(new RefusedPermissionDismissed("p1", _time.GetUtcNow()));
                Pass(1);
                Assert.Equal(1, claude.Stops);
                return;
        }

        Pass(29);
        Assert.Equal(0, claude.Stops);
        Pass(1);
        Assert.Equal(1, claude.Stops);
    }

    // ---- idle-stop.scheduled-wakeup ----

    [Theory]
    [Trait("AC", "idle-stop.scheduled-wakeup")]
    [InlineData(null)]
    [InlineData("2e242696")]
    public async Task AWakeupThatIsStillToCome_KeepsTheClaude_UntilTheLimitAfterIt(string? wakeup)
    {
        Watch(Limit);
        var claude = await AnsweredLead();
        claude.Raise(new WakeupScheduled(claude.SessionId, wakeup, Now.AddMinutes(50), false));

        Pass(79);
        Assert.Equal(0, claude.Stops);
        Pass(1);
        Assert.Equal(1, claude.Stops);
    }

    [Fact]
    [Trait("AC", "idle-stop.scheduled-wakeup")]
    public async Task ARepeatingWakeup_KeepsTheClaude_UntilItIsCancelled()
    {
        Watch(Limit);
        var claude = await AnsweredLead();
        claude.Raise(new WakeupScheduled(claude.SessionId, "e0e5c14f", Now.AddMinutes(5), true));

        Pass(600);
        Assert.Equal(0, claude.Stops);

        claude.Raise(new WakeupCancelled(claude.SessionId, "e0e5c14f"));
        Pass(29);
        Assert.Equal(0, claude.Stops);
        Pass(1);
        Assert.Equal(1, claude.Stops);
    }

    // ---- idle-stop.message-race ----

    [Fact]
    [Trait("AC", "idle-stop.message-race")]
    public async Task AMessageDuringTheStop_WaitsForItsEnd_AndReachesOneNewClaudeOnce()
    {
        Watch(Limit);
        var claude = await AnsweredLead();
        claude.HoldStop = true;
        Pass(30);
        Assert.Equal(1, claude.Stops);

        var sent = _chats.SendAsync("w1", "two");
        var again = _chats.SendAsync("w1", "three");
        await Task.Delay(50);
        Assert.False(sent.IsCompleted);
        Assert.Single(_claudes);

        claude.EndStop();
        Assert.True(await sent.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(await again.WaitAsync(TimeSpan.FromSeconds(10)));

        Assert.Equal(2, _claudes.Count);
        Assert.Equal(["one"], claude.Sent);
        Assert.Equal(["two", "three"], _claudes[1].Sent);
        Assert.True(_claudes[1].Spec.Resume);
    }

    [Fact]
    [Trait("AC", "idle-stop.message-race")]
    public async Task AMessageBeforeTheLimit_KeepsTheClaude()
    {
        Watch(Limit);
        var claude = await AnsweredLead();
        Pass(29);

        Assert.True(await _chats.SendAsync("w1", "two"));
        Pass(5);

        Assert.Equal(0, claude.Stops);
        Assert.Equal(["one", "two"], Assert.Single(_claudes).Sent);
    }

    // ---- idle-stop.quiet ----

    [Fact]
    [Trait("AC", "idle-stop.quiet")]
    public async Task TheStop_ChangesNothingThatIsShown()
    {
        // The older chat of the workspace is stopped after the newer one opened: the newer one stays its conversation.
        Watch(Limit);
        var older = await AnsweredLead();
        var id = older.SessionId;
        _hub.Apply(new AgentSessionOpened(S1, "w1", "newer", _time.GetUtcNow().AddMinutes(1)));
        var before = _hub.State;

        Pass(31);

        var after = _hub.State;
        Assert.Equal(1, older.Stops);
        Assert.Equal((AgentSessionState.Stopped, true), (Session(id).State, Session(id).IsAsleep));
        Assert.Equal(before.Transcripts[id].Entries, after.Transcripts[id].Entries);
        Assert.Equal(before.Transcripts[id].LastActivityAt, after.Transcripts[id].LastActivityAt);
        Assert.Equal(before.Sessions.Single(s => s.SessionId == id).At, Session(id).At);
        Assert.Equal(S1, WorkspaceSessions.Find(after, "w1")!.SessionId);
        Assert.Equal(SessionActivity.Idle, WorkspaceSessions.ActivityOf(after, Session(id)));
    }

    [Fact]
    [Trait("AC", "idle-stop.quiet")]
    public async Task WhatTheHooksLeftInTheList_DoesNotBecomeATerminalsAgent()
    {
        Watch(Limit);
        var claude = await AnsweredLead();
        var id = claude.SessionId;
        ListedSession own = new(id.ToString(), AgentActivity.Waiting, Now);
        _hub.Apply(new WorkspacesListed([Ws("w1", activity: AgentActivity.Waiting, updated: Now) with { Sessions = new ListedSessions([own]) }], Now));
        var before = _hub.State;
        Assert.False(WorkspaceSessions.IsTerminalAgentActive(before, "w1"));

        Pass(31);

        Assert.True(Session(id).IsAsleep);
        Assert.False(WorkspaceSessions.IsTerminalAgentActive(_hub.State, "w1"));
        Assert.Equal(WorkspaceStatus.Of(before, before.Workspaces[0]), WorkspaceStatus.Of(_hub.State, _hub.State.Workspaces[0]));
    }

    // ---- idle-stop.keeps-settings ----

    [Fact]
    [Trait("AC", "idle-stop.keeps-settings")]
    public async Task TheResumedClaude_HasTheModeTheModelAndTheRulesOfTheConversation()
    {
        Watch(Limit);
        _agents.SaveDefaultPermissionMode(PermissionMode.Manual);
        var claude = await AnsweredLead();
        _permissions.Ask(Ask(claude.SessionId, "p1", "mkdir a", PermissionRisk.Normal));
        _agents.AnswerPermission("p1", PermissionAnswer.AllowForSession(new SessionRule("Bash", "mkdir *")));
        claude.Answer();
        _agents.SaveDefaultPermissionMode(PermissionMode.Auto);
        Pass(31);
        Assert.Equal(PermissionMode.Manual, _agents.PermissionModeOf(claude.SessionId));

        Assert.True(await _chats.SendAsync("w1", "two"));

        var spec = _claudes[1].Spec;
        Assert.Equal((PermissionMode.Manual, OwnModel), (spec.PermissionMode, spec.Model));
        Assert.Equal([new SessionRule("Bash", "mkdir *")], spec.AllowedRules);

        // They hold over a second stop too.
        _claudes[1].Answer();
        Pass(31);
        Assert.True(await _chats.SendAsync("w1", "three"));
        Assert.Equal(PermissionMode.Manual, _claudes[2].Spec.PermissionMode);
        Assert.Equal([new SessionRule("Bash", "mkdir *")], _claudes[2].Spec.AllowedRules);
    }

    [Fact]
    [Trait("AC", "idle-stop.keeps-settings")]
    public async Task AModePickedWhileNoClaudeRuns_IsTheModeOfTheNextMessage()
    {
        Watch(Limit);
        var claude = await AnsweredLead();
        Pass(31);

        await _agents.SetPermissionModeAsync(claude.SessionId, PermissionMode.AcceptEdits);

        Assert.Equal(PermissionMode.AcceptEdits, _agents.PermissionModeOf(claude.SessionId));
        Assert.Empty(claude.ModeSets);
        Assert.True(await _chats.SendAsync("w1", "two"));
        Assert.Equal(PermissionMode.AcceptEdits, _claudes[1].Spec.PermissionMode);
    }

    [Fact]
    [Trait("AC", "idle-stop.keeps-settings")]
    public async Task AfterAFailure_TheDefaultModeCounts_AndNoRules()
    {
        Watch(Limit);
        _agents.SaveDefaultPermissionMode(PermissionMode.Manual);
        var claude = await AnsweredLead();
        _permissions.Ask(Ask(claude.SessionId, "p1", "mkdir a", PermissionRisk.Normal));
        _agents.AnswerPermission("p1", PermissionAnswer.AllowForSession(new SessionRule("Bash", "mkdir *")));
        claude.Answer();
        _agents.SaveDefaultPermissionMode(PermissionMode.Auto);
        claude.Raise(new SessionEnded(claude.SessionId, false, 1, "boom"));

        Assert.True(await _chats.SendAsync("w1", "two"));

        Assert.Equal(PermissionMode.Auto, _claudes[1].Spec.PermissionMode);
        Assert.Empty(_claudes[1].Spec.AllowedRules);
    }

    // ---- idle-stop.setting ----

    [Fact]
    [Trait("AC", "idle-stop.setting")]
    public async Task WithoutALimit_NoClaudeIsStopped()
    {
        Watch(null);
        var claude = await AnsweredLead();

        Pass(6000);

        Assert.Equal(0, claude.Stops);
    }

    /// <summary>A claude whose stop ends it as the real one does, at once or when the test says so.</summary>
    private sealed class StoppableClaude(ClaudeSessionSpec spec) : IClaudeSession
    {
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ClaudeSessionSpec Spec { get; } = spec;

        public Guid SessionId => Spec.SessionId;

        public event EventHandler<ChatEvent>? EventReceived;

        public Task Completion => _completion.Task;

        public List<string> Sent { get; } = [];

        public List<PermissionMode> ModeSets { get; } = [];

        public int Stops { get; private set; }

        public bool HoldStop { get; set; }

        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SendAsync(string text, CancellationToken cancellationToken = default)
        {
            if (Stops > 0 || Completion.IsCompleted)
            {
                throw new InvalidOperationException("The session is not running.");
            }

            Sent.Add(text);
            return Task.CompletedTask;
        }

        public Task InterruptAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StopTaskAsync(string taskId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SetPermissionModeAsync(PermissionMode mode, CancellationToken cancellationToken = default)
        {
            ModeSets.Add(mode);
            Raise(new PermissionModeChanged(SessionId, mode));
            return Task.CompletedTask;
        }

        public Task StopAsync()
        {
            Stops++;
            if (!HoldStop)
            {
                EndStop();
            }

            return Completion;
        }

        public void EndStop() => Raise(new SessionEnded(SessionId, true, 0, string.Empty));

        public void Answer()
        {
            Raise(new SessionInitialized(SessionId, SessionId.ToString(), OwnModel));
            Raise(new AssistantText(SessionId, "ok"));
            Raise(new TurnCompleted(SessionId, "success", false, "ok", 0.1m, 0.1m));
        }

        public void Raise(ChatEvent e)
        {
            EventReceived?.Invoke(this, e);
            if (e is SessionEnded)
            {
                _completion.TrySetResult();
            }
        }
    }
}
