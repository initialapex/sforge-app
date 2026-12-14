using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

public sealed class RestoredSessionTests
{
    // After an app restart no claude of the app runs: an agent at work in the list is a terminal's, and the next
    // message would start a second one beside it.
    [Fact]
    [Trait("AC", "chat.start")]
    public void RestoredSession_DoesNotHideATerminalAgent()
    {
        var now = new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
        var id = Guid.NewGuid();
        var hub = new ForgeHub(null);
        hub.Apply(new RepositoryOpened(@"C:\repo", now));
        hub.Apply(new WorkspacesListed(
            [new WorkspaceInfo("a", "A", "feat", "implement", "feat/a", @"C:\repo\a", AgentActivity.Running, now)], now));

        hub.Apply(new SessionRestored(id, "a", "a-lead", [], now));
        Assert.True(WorkspaceSessions.IsTerminalAgentActive(hub.State, "a"));

        hub.Apply(new AgentSessionOpened(id, "a", "a-lead", now));
        Assert.False(WorkspaceSessions.IsTerminalAgentActive(hub.State, "a"));
    }
}
