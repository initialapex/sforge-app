using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>Talking with a workspace's agent: start, send, resume, stop (chat.start, chat.send, chat.stop).</summary>
public sealed class ConversationsTests
{
    private static Transcript TranscriptOf(ConversationFixture f) => Assert.Single(f.Hub.State.Transcripts).Value;

    [Fact]
    [Trait("AC", "chat.start")]
    public async Task FirstMessage_StartsTheLeadInTheWorktree_AndSendsTheText()
    {
        var f = new ConversationFixture();

        Assert.True(await f.Conversations.SendAsync(f.W.Id, "/sforge:forge"));

        var claude = Assert.Single(f.Launcher.Created);
        Assert.True(claude.Started);
        Assert.Equal("20261212-demo-lead", claude.Spec.Name);
        Assert.Equal(f.W.Path, claude.Spec.WorkingDirectory);
        Assert.Equal(ConversationFixture.SforgeExe, claude.Spec.SforgeExe);
        Assert.False(claude.Spec.Resume);
        Assert.Equal(["/sforge:forge"], claude.Sent);
        Assert.Equal(claude.SessionId, WorkspaceSessions.Find(f.Hub.State, f.W.Id)?.SessionId);
        Assert.Equal("/sforge:forge", Assert.IsType<DeveloperMessage>(Assert.Single(TranscriptOf(f).Entries)).Text);
    }

    [Fact]
    [Trait("AC", "chat.start")]
    public async Task ClaudeCannotStart_SaysWhy_AndTheNextTryStartsItAgain()
    {
        var f = new ConversationFixture();
        f.Launcher.StartError = new InvalidOperationException("claude was not found");

        Assert.False(await f.Conversations.SendAsync(f.W.Id, "hello"));

        Assert.Equal(SessionActivity.Failed, WorkspaceSessions.ActivityOf(f.Hub.State, f.W.Id));
        var line = Assert.IsType<SessionFailedEntry>(Assert.Single(TranscriptOf(f).Entries));
        Assert.Contains("claude was not found", line.StdErrTail);

        f.Launcher.StartError = null;
        Assert.True(await f.Conversations.SendAsync(f.W.Id, "hello"));

        // claude never answered, so there is nothing to --resume.
        Assert.False(f.Claude.Spec.Resume);
        Assert.Equal(["hello"], f.Claude.Sent);
    }

    [Fact]
    [Trait("AC", "chat.send")]
    public async Task WhileClaudeRuns_TheTextGoesToTheSameProcess()
    {
        var f = new ConversationFixture();
        await f.Conversations.SendAsync(f.W.Id, "one");

        Assert.True(await f.Conversations.SendAsync(f.W.Id, "two"));

        Assert.Equal(["one", "two"], Assert.Single(f.Launcher.Created).Sent);
        Assert.Equal(["one", "two"], TranscriptOf(f).Entries.OfType<DeveloperMessage>().Select(m => m.Text));
    }

    [Fact]
    [Trait("AC", "chat.send")]
    public async Task AfterClaudeEnded_TheSessionResumesWithItsCost_ThenGetsTheText()
    {
        var f = new ConversationFixture();
        await f.Conversations.SendAsync(f.W.Id, "one");
        var id = f.Claude.SessionId;
        await f.AnswerAndEndAsync(totalCost: 0.75m);

        Assert.True(await f.Conversations.SendAsync(f.W.Id, "two"));

        Assert.Equal(2, f.Launcher.Created.Count);
        Assert.Equal(id, f.Claude.Spec.SessionId);
        Assert.True(f.Claude.Spec.Resume);
        Assert.Equal(0.75m, f.Claude.Spec.LastTotalCostUsd);
        Assert.Equal(f.W.Path, f.Claude.Spec.WorkingDirectory);
        Assert.Equal(["two"], f.Claude.Sent);
    }

    [Fact]
    [Trait("AC", "chat.send")]
    public async Task RestoredSession_ResumesWithItsIdAndCost()
    {
        var f = new ConversationFixture();
        var id = Guid.NewGuid();
        f.Hub.Apply(new SessionRestored(
            id,
            f.W.Id,
            f.W.Id + "-lead",
            [
                new MessageSent(id, "one", InboxFixture.Now),
                new ChatEventReceived(new SessionInitialized(id, id.ToString(), "haiku"), InboxFixture.Now),
                new ChatEventReceived(new TurnCompleted(id, "success", false, "ok", 1.25m, 1.25m), InboxFixture.Now),
            ],
            InboxFixture.Now));

        Assert.True(await f.Conversations.SendAsync(f.W.Id, "two"));

        Assert.Equal(id, f.Claude.Spec.SessionId);
        Assert.True(f.Claude.Spec.Resume);
        Assert.Equal(1.25m, f.Claude.Spec.LastTotalCostUsd);
        Assert.Equal(["one", "two"], TranscriptOf(f).Entries.OfType<DeveloperMessage>().Select(m => m.Text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n ")]
    [Trait("AC", "chat.send")]
    public async Task BlankText_IsNotSent_AndStartsNothing(string text)
    {
        var f = new ConversationFixture();

        Assert.False(await f.Conversations.SendAsync(f.W.Id, text));

        Assert.Empty(f.Launcher.Created);
        Assert.Empty(f.Hub.State.Transcripts);
    }

    [Fact]
    [Trait("AC", "chat.stop")]
    public async Task Stop_InterruptsTheRunningTurnOnce_AndOnlyThen()
    {
        var f = new ConversationFixture();
        await f.Conversations.StopTurnAsync(f.W.Id);
        await f.Conversations.SendAsync(f.W.Id, "one");

        await f.Conversations.StopTurnAsync(f.W.Id);
        Assert.Equal(1, f.Claude.Interrupts);

        f.Claude.Raise(new TurnCompleted(f.Claude.SessionId, "error_during_execution", true, null, 0m, 0m) { Interrupted = true });
        await f.Conversations.StopTurnAsync(f.W.Id);

        Assert.Equal(1, f.Claude.Interrupts);
        Assert.True(Assert.IsType<TurnEndEntry>(TranscriptOf(f).Entries[^1]).Interrupted);
        Assert.Equal(SessionActivity.Idle, WorkspaceSessions.ActivityOf(f.Hub.State, f.W.Id));
    }

    [Fact]
    [Trait("AC", "app.close-while-running")]
    public async Task StopAllTurns_InterruptsTheRunningOnes_AndWaitsForTheirEnd()
    {
        var f = new ConversationFixture();
        await f.Conversations.SendAsync(f.W.Id, "one");

        var stopping = f.Conversations.StopAllTurnsAsync();
        Assert.Equal(1, f.Claude.Interrupts);
        Assert.False(stopping.IsCompleted);

        f.Claude.Raise(new TurnCompleted(f.Claude.SessionId, "error_during_execution", true, null, 0m, 0m) { Interrupted = true });
        await stopping.WaitAsync(TimeSpan.FromSeconds(10));

        await f.Conversations.StopAllTurnsAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1, f.Claude.Interrupts);
    }

    [Fact]
    [Trait("AC", "app.close-while-running")]
    public async Task StopAllTurns_DoesNotWaitLongerThanFiveSeconds()
    {
        var f = new ConversationFixture();
        await f.Conversations.SendAsync(f.W.Id, "one");

        var stopping = f.Conversations.StopAllTurnsAsync();
        Assert.False(stopping.IsCompleted);
        f.Time.Advance(TimeSpan.FromSeconds(5));

        await stopping.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
