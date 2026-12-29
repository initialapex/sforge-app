using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

public sealed class WaitingMattersTests
{
    // Judging the last manual case takes its notice away, also when the lead has not heard of it yet.
    [Fact]
    public void ChecksThatTheLeadWasNotToldOf_AreAnotherMatterThanTheCases()
    {
        Assert.NotEqual(KeyOf(AttentionRule.ManualCases), KeyOf(AttentionRule.ChecksUndelivered));

        static string KeyOf(AttentionRule rule) => Assert.Single(WaitingMatters.Of(
            new WorkRow(WorkRowKind.Workspace, "a", null, InboxSectionKey.Verify, SessionActivity.Waiting)
            {
                Attention = new WorkspaceAttention(rule, null!),
            })).Key;
    }
}
