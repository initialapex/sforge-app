using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>
/// After <c>/clear</c> claude goes on under a new session id: a later start resumes the conversation that was current,
/// while the app's own id stays the key of the session (chat.resume-after-clear; current-id, resume-id-shape decisions).
/// </summary>
public sealed class ClearResumeTests
{
    private const string B = "0c2f4028-80db-493c-b3dd-51bcbd9b8abf";
    private const string C = "c2596af2-ff4c-4e1e-9c02-9d08d3db6b5d";

    // One turn of the running claude that reports reportedId in its init line, as claude does after /clear.
    private static void Turn(ConversationFixture f, string reportedId, decimal totalCost)
    {
        var id = f.Claude.SessionId;
        f.Claude.Raise(new SessionInitialized(id, reportedId, "haiku"));
        f.Claude.Raise(new TurnCompleted(id, "success", false, string.Empty, totalCost, null));
    }

    private static Task EndAsync(ConversationFixture f)
    {
        f.Claude.Raise(new SessionEnded(f.Claude.SessionId, false, 0, string.Empty));
        return f.Claude.Completion;
    }

    [Fact]
    [Trait("AC", "chat.resume-after-clear")]
    public async Task AfterClear_TheNextStartResumesTheNewId_UnderTheAppsOwnSession()
    {
        var f = new ConversationFixture();
        await f.Conversations.SendAsync(f.W.Id, "remember kiwi");
        var a = f.Claude.SessionId;
        Turn(f, a.ToString(), 0.0079m);
        await f.Conversations.SendAsync(f.W.Id, "/clear");
        Turn(f, B, 0m);
        await f.Conversations.SendAsync(f.W.Id, "remember mango");
        Turn(f, B, 0.002m);
        await EndAsync(f);

        Assert.True(await f.Conversations.SendAsync(f.W.Id, "which words?"));

        Assert.Equal(2, f.Launcher.Created.Count);
        Assert.True(f.Claude.Spec.Resume);
        Assert.Equal(B, f.Claude.Spec.ResumeId);
        Assert.Equal(a, f.Claude.Spec.SessionId);
        Assert.Equal(a, WorkspaceSessions.Find(f.Hub.State, f.W.Id)?.SessionId);
        Assert.Equal(0.002m, f.Claude.Spec.LastTotalCostUsd);
        Assert.Equal(["which words?"], f.Claude.Sent);
    }

    [Fact]
    [Trait("AC", "chat.resume-after-clear")]
    public async Task AfterClear_ARestartOfTheEndedSessionResumesTheNewId()
    {
        var f = new ConversationFixture();
        await f.Conversations.SendAsync(f.W.Id, "remember kiwi");
        var a = f.Claude.SessionId;
        Turn(f, a.ToString(), 0.0079m);
        await f.Conversations.SendAsync(f.W.Id, "/clear");
        Turn(f, B, 0m);
        await EndAsync(f);

        await f.Sessions.RestartAsync(a);

        Assert.Equal(2, f.Launcher.Created.Count);
        Assert.True(f.Claude.Spec.Resume);
        Assert.Equal(B, f.Claude.Spec.ResumeId);
        Assert.Equal(a, f.Claude.Spec.SessionId);
    }

    [Fact]
    [Trait("AC", "chat.resume-after-clear")]
    public async Task RestoredAfterClear_ResumesTheNewId()
    {
        var f = new ConversationFixture();
        var a = Guid.NewGuid();
        var now = InboxFixture.Now;
        f.Hub.Apply(new SessionRestored(
            a,
            f.W.Id,
            f.W.Id + "-lead",
            [
                new MessageSent(a, "remember kiwi", now),
                new ChatEventReceived(new SessionInitialized(a, a.ToString(), "haiku"), now),
                new ChatEventReceived(new TurnCompleted(a, "success", false, "ok", 0.0079m, 0.0079m), now),
                new MessageSent(a, "/clear", now),
                new ChatEventReceived(new SessionInitialized(a, B, "haiku"), now),
                new ChatEventReceived(new TurnCompleted(a, "success", false, string.Empty, 0m, null), now),
                new MessageSent(a, "remember mango", now),
                new ChatEventReceived(new SessionInitialized(a, B, "haiku"), now),
                new ChatEventReceived(new TurnCompleted(a, "success", false, "ok", 0.002m, 0.002m), now),
            ],
            now));

        Assert.True(await f.Conversations.SendAsync(f.W.Id, "which words?"));

        Assert.True(f.Claude.Spec.Resume);
        Assert.Equal(B, f.Claude.Spec.ResumeId);
        Assert.Equal(a, f.Claude.Spec.SessionId);
        Assert.Equal(0.002m, f.Claude.Spec.LastTotalCostUsd);

        // panel-after-restart: the conversation stays as it was, the messages before /clear included.
        var transcript = Assert.Single(f.Hub.State.Transcripts).Value;
        Assert.Equal(
            ["remember kiwi", "/clear", "remember mango", "which words?"],
            transcript.Entries.OfType<DeveloperMessage>().Select(m => m.Text));
    }

    [Fact]
    [Trait("AC", "chat.resume-after-clear")]
    public async Task ClearTwice_ResumesTheLastId()
    {
        var f = new ConversationFixture();
        await f.Conversations.SendAsync(f.W.Id, "remember kiwi");
        var a = f.Claude.SessionId;
        Turn(f, a.ToString(), 0.0079m);
        await f.Conversations.SendAsync(f.W.Id, "/clear");
        Turn(f, B, 0m);
        await f.Conversations.SendAsync(f.W.Id, "remember mango");
        Turn(f, B, 0.002m);
        await f.Conversations.SendAsync(f.W.Id, "/clear");
        Turn(f, C, 0m);
        await f.Conversations.SendAsync(f.W.Id, "remember plum");
        Turn(f, C, 0.003m);
        await EndAsync(f);

        Assert.True(await f.Conversations.SendAsync(f.W.Id, "which words?"));

        Assert.Equal(C, f.Claude.Spec.ResumeId);
        Assert.Equal(a, f.Claude.Spec.SessionId);
        Assert.Equal(0.003m, f.Claude.Spec.LastTotalCostUsd);
    }

    [Fact]
    [Trait("AC", "chat.resume-after-clear")]
    public async Task WithoutClear_ResumesTheAppsOwnId()
    {
        var f = new ConversationFixture();
        await f.Conversations.SendAsync(f.W.Id, "remember kiwi");
        var a = f.Claude.SessionId;
        await f.AnswerAndEndAsync(totalCost: 0.75m);

        Assert.True(await f.Conversations.SendAsync(f.W.Id, "which word?"));

        Assert.True(f.Claude.Spec.Resume);
        Assert.Equal(a.ToString(), f.Claude.Spec.ResumeId);
        Assert.Equal(a, f.Claude.Spec.SessionId);
        Assert.Equal(0.75m, f.Claude.Spec.LastTotalCostUsd);
    }
}
