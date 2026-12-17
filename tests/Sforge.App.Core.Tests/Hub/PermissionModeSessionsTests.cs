using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>
/// The permission mode of the app's sessions: new and resumed ones start in the default from the settings, and a
/// running one switches when the developer picks another (default-mode, resume-mode, mode-switch).
/// </summary>
public sealed class PermissionModeSessionsTests
{
    [Fact]
    [Trait("AC", "permission-mode.start-default")]
    public async Task NewChat_StartsInTheDefaultMode()
    {
        var f = new ConversationFixture(modes: new FakePermissionModeStore(PermissionMode.AcceptEdits));

        Assert.NotNull(await f.Conversations.StartChatAsync("look at X"));

        Assert.Equal(PermissionMode.AcceptEdits, Assert.Single(f.Launcher.Created).Spec.PermissionMode);
    }

    [Fact]
    [Trait("AC", "permission-mode.start-default")]
    public async Task WorkspaceLead_StartsInTheDefaultMode()
    {
        var f = new ConversationFixture(modes: new FakePermissionModeStore(PermissionMode.AcceptEdits));

        Assert.True(await f.Conversations.SendAsync(f.W.Id, "/sforge:forge"));

        var claude = Assert.Single(f.Launcher.Created);
        Assert.Equal("20261212-demo-lead", claude.Spec.Name);
        Assert.Equal(PermissionMode.AcceptEdits, claude.Spec.PermissionMode);
    }

    [Fact]
    [Trait("AC", "permission-mode.start-default")]
    public async Task ResumedSession_StartsInTheDefaultMode()
    {
        var f = new ConversationFixture(modes: new FakePermissionModeStore(PermissionMode.AcceptEdits));
        await f.Conversations.SendAsync(f.W.Id, "one");
        await f.AnswerAndEndAsync();

        Assert.True(await f.Conversations.SendAsync(f.W.Id, "two"));

        Assert.True(f.Claude.Spec.Resume);
        Assert.Equal(PermissionMode.AcceptEdits, f.Claude.Spec.PermissionMode);
    }

    [Fact]
    [Trait("AC", "permission-mode.start-default")]
    public async Task RestartedSession_StartsInTheDefaultMode()
    {
        var f = new ConversationFixture(modes: new FakePermissionModeStore(PermissionMode.AcceptEdits));
        await f.Conversations.SendAsync(f.W.Id, "one");
        var id = f.Claude.SessionId;
        await f.AnswerAndEndAsync();

        await f.Sessions.RestartAsync(id);

        Assert.True(f.Claude.Spec.Resume);
        Assert.Equal(PermissionMode.AcceptEdits, f.Claude.Spec.PermissionMode);
    }

    [Fact]
    [Trait("AC", "chat-mode.pick")]
    public void TheDefault_IsTheSavedOne_AndAPickSavesIt()
    {
        var store = new FakePermissionModeStore(PermissionMode.Auto);
        var f = new ConversationFixture(modes: store);
        Assert.Equal(PermissionMode.Auto, f.Conversations.DefaultPermissionMode);

        f.Conversations.SaveDefaultPermissionMode(PermissionMode.AcceptEdits);

        Assert.Equal([PermissionMode.AcceptEdits], store.Saved);
        Assert.Equal(PermissionMode.AcceptEdits, f.Conversations.DefaultPermissionMode);
    }

    [Fact]
    [Trait("AC", "chat-mode.pick")]
    public async Task RunningSession_SwitchesItsClaude_AndRunsInTheNewMode()
    {
        var f = new ConversationFixture(modes: new FakePermissionModeStore(PermissionMode.Auto));
        var id = (await f.Conversations.StartChatAsync("look at X"))!.Value;
        Assert.Equal(PermissionMode.Auto, f.Conversations.PermissionModeOf(id));

        await f.Conversations.SetPermissionModeAsync(id, PermissionMode.AcceptEdits);

        Assert.Equal([PermissionMode.AcceptEdits], f.Claude.ModeSets);
        Assert.Equal(PermissionMode.AcceptEdits, f.Conversations.PermissionModeOf(id));
    }

    [Fact]
    [Trait("AC", "chat-mode.pick")]
    public async Task RefusedSwitch_FailsWithClaudesReason_AndKeepsTheMode()
    {
        var f = new ConversationFixture(modes: new FakePermissionModeStore(PermissionMode.Auto));
        var id = (await f.Conversations.StartChatAsync("look at X"))!.Value;
        f.Claude.ModeSetError = "nope";

        var failed = await Assert.ThrowsAsync<PermissionModeException>(() => f.Conversations.SetPermissionModeAsync(id, PermissionMode.Manual));

        Assert.Equal("nope", failed.Reason);
        Assert.Equal(PermissionMode.Auto, f.Conversations.PermissionModeOf(id));
    }

    [Fact]
    [Trait("AC", "chat-mode.pick-idle")]
    public async Task EndedSession_HasNoRunningMode_AndCannotSwitch()
    {
        var f = new ConversationFixture(modes: new FakePermissionModeStore(PermissionMode.Auto));
        await f.Conversations.SendAsync(f.W.Id, "one");
        var id = f.Claude.SessionId;
        await f.AnswerAndEndAsync();

        Assert.Null(f.Conversations.PermissionModeOf(id));
        await Assert.ThrowsAsync<PermissionModeException>(() => f.Conversations.SetPermissionModeAsync(id, PermissionMode.Manual));
        Assert.Empty(f.Claude.ModeSets);
    }

    [Fact]
    [Trait("AC", "chat-mode.pick-idle")]
    public void UnknownSession_HasNoRunningMode()
    {
        var f = new ConversationFixture(modes: new FakePermissionModeStore(PermissionMode.Auto));

        Assert.Null(f.Conversations.PermissionModeOf(Guid.NewGuid()));
    }
}
