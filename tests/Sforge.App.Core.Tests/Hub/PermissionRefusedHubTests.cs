using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>An answer to a prompt that claude withdrew (refused-permission, refused-in-hub).</summary>
public sealed class PermissionRefusedHubTests
{
    private static readonly Guid S = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb27");

    private readonly ForgeHub _hub = new(null);
    private readonly RefusingBroker _broker = new();
    private readonly AgentSessions _sessions;

    public PermissionRefusedHubTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("w1")], Now));
        _hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        _sessions = new AgentSessions(_hub, new FakeSessionLauncher().Create, _broker, new FakeTimeProvider(Now));
        _hub.Apply(new PermissionRequested(Ask(S, "p", "git push", PermissionRisk.Risky), Now));
    }

    private PermissionEntry Entry => _hub.State.Transcripts[S].Entries.OfType<PermissionEntry>().Single();

    [Fact]
    [Trait("AC", "permission-card.refused")]
    public void ARefusedAnswer_KeepsTheCard_ButNothingWaits()
    {
        Assert.False(_sessions.AnswerPermission("p", PermissionAnswer.AllowOnce));

        Assert.Equal("p", Assert.Single(_hub.State.Refused).Ask.RequestId);
        Assert.Empty(_hub.State.Permissions);
        Assert.Equal(PermissionOutcome.Refused, Entry.Outcome);
    }

    [Fact]
    [Trait("AC", "permission-card.refused")]
    public void Dismissing_RemovesTheCard_AndTheConversationSaysWithdrawn()
    {
        _sessions.AnswerPermission("p", PermissionAnswer.AllowOnce);
        Assert.Single(_hub.State.Refused);

        _hub.Apply(new RefusedPermissionDismissed("p", Now));

        Assert.Empty(_hub.State.Refused);
        Assert.Equal(PermissionOutcome.Withdrawn, Entry.Outcome);
    }

    [Fact]
    [Trait("AC", "permission-card.refused")]
    public void APromptWithdrawnBeforeAnyPress_LeavesNoCard()
    {
        _broker.Withdraw(new PermissionWithdrawn(S, "p"));

        Assert.Empty(_hub.State.Refused);
        Assert.Equal(PermissionOutcome.Withdrawn, Entry.Outcome);
    }

    [Fact]
    [Trait("AC", "permission-card.refused")]
    public void APromptAnsweredOnTheOtherSide_KeepsThatAnswer()
    {
        _hub.Apply(new PermissionResolved("p", Now) { Answer = PermissionAnswer.AllowOnce });

        _sessions.AnswerPermission("p", PermissionAnswer.Deny(null));

        Assert.Empty(_hub.State.Refused);
        Assert.Equal(PermissionOutcome.Allowed, Entry.Outcome);
    }

    [Fact]
    [Trait("AC", "permission-card.refused")]
    public void TheEndOfTheSession_RemovesTheCard()
    {
        _sessions.AnswerPermission("p", PermissionAnswer.AllowOnce);
        Assert.Single(_hub.State.Refused);

        _hub.Apply(new AgentSessionEnded(S, true, 0, null, Now));

        Assert.Empty(_hub.State.Refused);
        Assert.Equal(PermissionOutcome.Withdrawn, Entry.Outcome);
    }

    // A broker whose requests are gone: every answer is refused.
    private sealed class RefusingBroker : IPermissionEvents
    {
        public event EventHandler<PermissionAsked>? PermissionAsked
        {
            add { }
            remove { }
        }

        public event EventHandler<PermissionWithdrawn>? PermissionWithdrawn;

        public bool Answer(string requestId, PermissionAnswer answer) => false;

        public void Withdraw(PermissionWithdrawn withdrawn) => PermissionWithdrawn?.Invoke(this, withdrawn);
    }
}
