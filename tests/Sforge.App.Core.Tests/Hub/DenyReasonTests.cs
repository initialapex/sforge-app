using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The reason begun for denying a prompt, which every screen that shows the prompt shares (drafts-in-hub).</summary>
public sealed class DenyReasonTests
{
    private static readonly Guid S = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb28");

    private readonly ForgeHub _hub = new(null);
    private readonly List<HubChange> _changes = [];

    public DenyReasonTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("w1")], Now));
        _hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        _hub.Apply(new PermissionRequested(Ask(S, "p", "git push", PermissionRisk.Risky), Now));
        _hub.Changed += (_, e) => _changes.AddRange(e.Changes);
    }

    private void Write(string requestId, string reason) => _hub.Apply(new DenyReasonSet(requestId, reason, Now));

    [Fact]
    public void AReason_IsKeptForAWaitingPromptOnly_AndTellsItsChangeOnce()
    {
        Write("p", "not yet");
        Write("p", "not yet");
        Write("unknown", "not yet");

        Assert.Equal("not yet", Assert.Single(_hub.State.DenyReasons).Value);
        Assert.Equal<HubChange>([new DenyReasonChanged("p")], _changes);

        Write("p", string.Empty);
        Assert.Empty(_hub.State.DenyReasons);
    }

    [Fact]
    public void AReason_LeavesWithItsPrompt()
    {
        Write("p", "not yet");
        _hub.Apply(new PermissionResolved("p", Now) { Answer = PermissionAnswer.AllowOnce });
        Assert.Empty(_hub.State.DenyReasons);

        _hub.Apply(new PermissionRequested(Ask(S, "p2", "git push", PermissionRisk.Risky), Now));
        Write("p2", "not yet");
        _hub.Apply(new AgentSessionEnded(S, false, 1, null, Now));
        Assert.Empty(_hub.State.DenyReasons);
    }
}
