using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The hint above the cases says that manual cases come later: untrue once they wait for the developer.</summary>
public sealed class ChecksHintTests
{
    private readonly DetailHarness _h = new();

    [Theory]
    [InlineData("implement", false)]
    [InlineData("verify", true)]
    [InlineData("integrate", true)]
    [InlineData("pr", true)]
    public void Hint_ShowsOnlyWhileManualCasesDoNotWaitYet(string phase, bool isWaiting)
    {
        _h.List(Ws("w1", phase, AgentActivity.Idle));
        _h.Read("w1", Req(cases: [Case("m1", "manual", "Gm", ["look"], null)]), Verify(NoResult("m1", "manual")));
        var page = _h.Create();
        page.Open("w1");

        Assert.Equal(isWaiting ? CaseResult.WaitingForYou : CaseResult.LaterPhase, Assert.Single(page.ManualCases).Result);
        Assert.Equal(isWaiting, page.ChecksHint is null);
    }
}
