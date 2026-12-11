using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The detail page after its workspace ended while a reread of the deleted worktree failed.</summary>
public sealed class WorkspaceGoneTests
{
    private readonly DetailHarness _h = new();

    [Fact]
    [Trait("AC", "detail.gone")]
    public void ReadFailedOnTheDeletedWorktree_ThenGone_ShowsOnlyTheGoneLine()
    {
        _h.List(Ws("w1"), Ws("w2"));
        _h.Read("w1", Req(goal: "G1"), Verify());
        var page = _h.Create();
        page.Open("w1");

        _h.Fail("w1", @"C:\tools\sforge.exe could not be started.");
        _h.List(Ws("w2"));

        Assert.True(page.IsGone);
        Assert.Null(page.ErrorText);
        Assert.Equal("G1", page.Goal);
    }
}
