using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>Manual cases wait for the developer only once no agent works any more (manual-after-agents).</summary>
public sealed class ManualAfterAgentsTests
{
    private const string Art = "8e5a0000-1111-2222-3333-444455556666";

    private static readonly string[] None = [];
    private static readonly string[] Both = ["m1", "m2"];

    // The workspace list, the counts and the workspace screen all say the same.
    private static void Waiting(HubState hub, bool isWaiting)
    {
        var workspace = hub.Workspaces.Single() with { Phase = "verify" };
        var detail = Detail(workspace.Id, verify: Verify(Manual("m1", ok: false, recorded: false), Manual("m2", ok: false, recorded: false)));
        var state = hub with { Workspaces = [workspace], Details = new Dictionary<string, WorkspaceDetail>(StringComparer.Ordinal) { [workspace.Id] = detail } };

        var attention = WorkspaceAttention.Of(state, workspace, detail);
        Assert.Equal((isWaiting ? 2 : 0, isWaiting), (attention.ManualCases, attention.Rule == AttentionRule.ManualCases));
        Assert.Equal(isWaiting ? Both : None, WorkspaceAttention.ManualCasesWaiting(state, workspace, detail));
        Assert.Equal(isWaiting, WorkRows.Of(state).Single().IsWaiting);
        Assert.Equal(isWaiting ? 1 : 0, WorkRows.CountWaiting(state));
        Assert.Equal(Both, WorkspaceAttention.ManualCasesToCheck(workspace.Phase, detail));
    }

    [Fact]
    public void WhileTheLeadOrASubagentWorks_TheyDoNotWait_AndACommandAloneDoesNotHoldThemBack()
    {
        var f = new StageFixture();
        Waiting(f.Hub.State, false);

        f.Start("a", "sforge:verifier", "verify", background: true);
        f.Command("server", "the program to look at");
        f.EndTurn();
        Waiting(f.Hub.State, false);

        f.End("a");
        Waiting(f.Hub.State, true);

        f.End("server");
        Waiting(f.Hub.State, true);
    }

    [Theory]
    [InlineData(AgentActivity.Running, false)]
    [InlineData(AgentActivity.Idle, true)]
    public void ALeadInATerminal_HoldsThemBackToo(AgentActivity activity, bool isWaiting) =>
        Waiting(new StageFixture([new ListedSession(Art, activity, Now) { Role = "lead" }], hasLead: false).Hub.State, isWaiting);
}
