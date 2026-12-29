using Sforge.App.Core.Checks;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Checks;

/// <summary>Which manual checks make a workspace wait for the developer, for the banner and the lists alike.</summary>
public sealed class ManualCheckWaitTests : IDisposable
{
    private const string Repo = @"C:\work\repo";
    private const string Head = "aaaaaaa111111111111111111111111111111111";
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.FromHours(8));

    private readonly ForgeHub _hub = new(null);
    private readonly DirectoryInfo _worktree = Directory.CreateTempSubdirectory("manual-check-");

    public void Dispose() => _worktree.Delete(recursive: true);

    private void Read(string phase, string? result, string by = "developer", CheckHandoff? handoff = null, string head = Head)
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([new WorkspaceInfo("w", "W", "feat", phase, "feat/w", _worktree.FullName, AgentActivity.Idle, null)], Now));
        var none = new Dictionary<string, string>();
        var req = new ReqView("req.md", none, "goal", [], [new CaseView("m", "manual", "no", null, [], null, none)], [], new ProgressView([], null, 0, 0));
        var latest = result is null ? null : new LatestResult(result, Head, by, null, "note", Now);
        var isOk = result == "PASS" && head == Head;
        var item = new CaseVerification("m", "manual", latest, latest is not null && head == Head, isOk, isOk ? null : "problem");
        _hub.Apply(new DetailsRead("w", req, new VerifyList(head, [item], new VerifySummary(1, 0, 0, 0, 0, 0)), Now) { Handoff = handoff });
    }

    private WorkspaceAttention Attention => WorkspaceAttention.Of(_hub.State, _hub.State.Workspaces.Single(), _hub.State.Details["w"]);

    private WorkRow Row => WorkRows.Of(_hub.State).Single();

    [Theory]
    [InlineData("verify")]
    [InlineData("integrate")]
    [InlineData("pr")]
    [Trait("AC", "manual-check.observation")]
    public void AnAgentsObservation_StillWaitsForTheDeveloper(string phase)
    {
        Read(phase, "INCONCLUSIVE", by: "verifier");

        Assert.Equal((AttentionRule.ManualCases, 1), (Attention.Rule, Attention.ManualCases));
        Assert.Equal(["m"], Assert.IsType<VerifyItem>(Row.Item).ManualCaseIds);
        Assert.True(Row.IsWaiting);
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("integrate")]
    [InlineData("pr")]
    [Trait("AC", "manual-check.observation")]
    public void AnAgentsFailure_WaitsForTheAgent(string phase)
    {
        Read(phase, "FAIL", by: "verifier");

        Assert.Equal((AttentionRule.Idle, 0), (Attention.Rule, Attention.ManualCases));
        Assert.False(Row.IsWaiting);
    }

    [Fact]
    [Trait("AC", "manual-check.undelivered-waits")]
    public void AJudgedWorkspaceWhoseLeadDoesNotKnow_Waits_UntilItIsTold()
    {
        Read("verify", "PASS", handoff: new CheckHandoff(Head, Now));

        Assert.Equal(AttentionRule.ChecksUndelivered, Attention.Rule);
        Assert.Equal(SessionActivity.Waiting, Attention.Activity);
        Assert.True(Row.IsWaiting);

        Read("verify", "PASS", handoff: CheckHandoff.None);
        Assert.False(Row.IsWaiting);
    }

    [Fact]
    [Trait("AC", "manual-check.undelivered-waits")]
    public void ANewHead_AsksForTheChecksAgain_NotForTheOldHandoff()
    {
        Read("verify", "PASS", handoff: new CheckHandoff(Head, Now), head: "bbbbbbb222222222222222222222222222222222");

        Assert.Equal((AttentionRule.ManualCases, 1), (Attention.Rule, Attention.ManualCases));
        Assert.Equal(new CheckHandoff(Head, Now), _hub.State.Details["w"].Handoff);
    }

    [Fact]
    [Trait("AC", "manual-check.undelivered-waits")]
    public void TheHandoff_SurvivesARestart()
    {
        var handoff = new CheckHandoff(Head, Now);
        new CheckHandoffStore().Write(_worktree.FullName, handoff);

        Assert.Equal(handoff, new CheckHandoffStore().Read(_worktree.FullName));

        new CheckHandoffStore().Write(_worktree.FullName, CheckHandoff.None);
        Assert.Equal(CheckHandoff.None, new CheckHandoffStore().Read(_worktree.FullName));
    }
}
