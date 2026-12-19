using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>No claude starts without a sforge.exe whose guard it can run (guard-find-or-refuse decision).</summary>
public sealed class GuardedStartTests
{
    private const string New = @"C:\p\sforge\0.6.0\tools\sforge.exe";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    private readonly FakeSforgeFinder _finder = new(New);
    private readonly ConversationFixture _f;

    public GuardedStartTests() => _f = new ConversationFixture(sforge: _finder);

    private int Messages(Guid id, string text) =>
        _f.Hub.State.Transcripts[id].Entries.OfType<DeveloperMessage>().Count(m => m.Text == text);

    [Theory]
    [InlineData("chat")]
    [InlineData("task")]
    [InlineData("issue")]
    [InlineData("workspace")]
    [Trait("AC", "guard.find-again")]
    public async Task EveryStart_RunsTheGuardOfTheExeThatWasFound(string start)
    {
        _ = start switch
        {
            "chat" => await _f.Conversations.StartChatAsync("hi") is not null,
            "task" => await _f.Conversations.StartNewTaskAsync("hi") is not null,
            "issue" => await _f.Conversations.StartIssueTaskAsync(12, "Crash") is not null,
            _ => await _f.Conversations.SendAsync(_f.W.Id, "hi"),
        };

        Assert.Equal(New, Assert.Single(_f.Launcher.Created).Spec.SforgeExe);
        Assert.True(_f.Claude.Started);
        Assert.Equal([ConversationFixture.SforgeExe], _finder.Known);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "guard.find-again")]
    public async Task ARestart_LooksAgain_FromTheExeTheAppKnowsNow(bool chat)
    {
        if (chat)
        {
            await _f.Conversations.StartChatAsync("hi");
        }
        else
        {
            await _f.Conversations.SendAsync(_f.W.Id, "hi");
        }

        await _f.AnswerAndEndAsync().WaitAsync(Limit);
        const string used = @"C:\other\sforge.exe";
        const string newest = @"C:\newest\sforge.exe";
        _f.Conversations.Use(used);
        _finder.Path = newest;

        await _f.Sessions.RestartAsync(_f.Claude.SessionId).WaitAsync(Limit);

        Assert.Equal(used, _finder.Known[^1]);
        Assert.Equal(newest, _f.Claude.Spec.SforgeExe);
        Assert.True(_f.Claude.Spec.Resume);
    }

    [Fact]
    [Trait("AC", "guard.refuse-without")]
    public async Task AChatWithoutAnExe_StartsNoClaude_AndKeepsItsMessageAndTheReason()
    {
        _finder.Path = null;

        Assert.Null(await _f.Conversations.StartChatAsync("look at X"));

        Assert.DoesNotContain(_f.Launcher.Created, c => c.Started);
        var session = Assert.Single(_f.Hub.State.Sessions);
        Assert.Equal((true, AgentSessionState.Failed), (session.IsChat, session.State));
        Assert.Collection(
            _f.Hub.State.Transcripts[session.SessionId].Entries,
            e => Assert.Equal("look at X", Assert.IsType<DeveloperMessage>(e).Text),
            e => Assert.Equal((-1, FakeSforgeFinder.NotFound), (Assert.IsType<SessionFailedEntry>(e).ExitCode, ((SessionFailedEntry)e).StdErrTail)));
    }

    [Fact]
    [Trait("AC", "guard.refuse-without")]
    public async Task AWorkspaceMessageWithoutAnExe_IsNotSent_AndTheSessionSaysWhy()
    {
        _finder.Path = null;

        Assert.False(await _f.Conversations.SendAsync(_f.W.Id, "go on"));

        Assert.DoesNotContain(_f.Launcher.Created, c => c.Started);
        var session = Assert.Single(_f.Hub.State.Sessions);
        Assert.Equal((AgentSessionState.Failed, FakeSforgeFinder.NotFound), (session.State, session.StdErrTail));
    }

    [Fact]
    [Trait("AC", "guard.refuse-without")]
    public async Task RetryOfThatChat_StillFailsWithoutAnExe_ThenStartsAndSendsTheMessageOnce()
    {
        _finder.Path = null;
        await _f.Conversations.StartChatAsync("look at X");
        var id = Assert.Single(_f.Hub.State.Sessions).SessionId;

        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => _f.Sessions.RestartAsync(id).WaitAsync(Limit));
        _finder.Path = New;
        await _f.Sessions.RestartAsync(id).WaitAsync(Limit);

        Assert.Equal((id, New, false), (_f.Claude.SessionId, _f.Claude.Spec.SforgeExe, _f.Claude.Spec.Resume));
        Assert.Equal(["look at X"], _f.Claude.Sent);
        Assert.Equal(1, Messages(id, "look at X"));
        Assert.Equal(AgentSessionState.Running, Assert.Single(_f.Hub.State.Sessions).State);
    }
}
