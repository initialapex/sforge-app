using Sforge.App.Core.Checks;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Groups;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>How the hub holds the handoff of the manual checks (handoff-state decision).</summary>
public sealed class CheckHandoffHubTests : IDisposable
{
    private const string A = @"C:\work\a";
    private const string B = @"C:\work\b";
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.FromHours(8));
    private static readonly CheckHandoff Handoff = new("aaaaaaa111111111111111111111111111111111", Now);

    private readonly ForgeHub _hub = new(null);
    private readonly DirectoryInfo _worktree = Directory.CreateTempSubdirectory("check-handoff-");

    public void Dispose() => _worktree.Delete(recursive: true);

    private void OpenWithDetails(string repository)
    {
        _hub.Apply(new RepositoryOpened(repository, Now));
        _hub.Apply(new WorkspacesListed([new WorkspaceInfo("w", "W", "feat", "verify", "feat/w", repository + @"\w", AgentActivity.Idle, null)], Now));
        _hub.Apply(new DetailsRead("w", null, new VerifyList(Handoff.Head!, [], new VerifySummary(0, 0, 0, 0, 0, 0)), Now));
    }

    [Fact]
    public void AFailedRead_AndAReadWithoutIt_KeepTheHandoff()
    {
        OpenWithDetails(A);
        _hub.Apply(new CheckHandoffChanged(A, "w", Handoff, Now));
        _hub.Apply(new DetailsFailed("w", "busy", Now));
        _hub.Apply(new DetailsRead("w", null, null, Now));

        Assert.Equal(Handoff, _hub.State.Details["w"].Handoff);
    }

    [Fact]
    public void AfterASwitch_TheHandoffGoesToItsOwnRepository_NotToTheOneWithTheSameWorkspaceId()
    {
        _hub.Apply(new RepositoryOpened(A, Now));
        _hub.Apply(new GroupOpened([A, B], Now));
        OpenWithDetails(A);
        OpenWithDetails(B);

        _hub.Apply(new CheckHandoffChanged(A, "w", Handoff, Now));

        Assert.Equal(CheckHandoff.None, _hub.State.Details["w"].Handoff);
        Assert.Equal(Handoff, _hub.State.In(A)!.Details["w"].Handoff);
        Assert.Equal(AttentionRule.ChecksUndelivered, WorkRows.Of(_hub.State.In(A)!).Single().Attention!.Rule);
    }

    [Fact]
    public void AWorkspaceWhoseLeadWasNotTold_WaitsSinceTheLastVerdict()
    {
        OpenWithDetails(A);
        _hub.Apply(new CheckHandoffChanged(A, "w", Handoff, Now.AddMinutes(5)));

        Assert.Equal((true, Now), (WorkRows.Of(_hub.State).Single().IsWaiting, WorkRows.Of(_hub.State).Single().WaitingSince));
    }

    [Fact]
    public void AnUnreadableHandoffFile_IsNoHandoff()
    {
        Directory.CreateDirectory(Path.Combine(_worktree.FullName, ".sforge"));
        File.WriteAllText(Path.Combine(_worktree.FullName, ".sforge", CheckHandoffStore.FileName), "{ half");

        Assert.Equal(CheckHandoff.None, new CheckHandoffStore().Read(_worktree.FullName));
    }
}
