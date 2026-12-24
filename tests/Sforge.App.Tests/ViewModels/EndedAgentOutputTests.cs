using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.PermissionCardHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A claude that another program ended has the exit code -1, as one that could not start; only the latter has a reason.</summary>
public sealed class EndedAgentOutputTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [Trait("AC", "failure-output.banner")]
    public void TheBanner_ShowsTheExitCode(string? tail)
    {
        var h = new PermissionCardHarness();
        h.H.Hub.Apply(new AgentSessionEnded(S, false, -1, tail, DetailHarness.Now));

        var failure = Assert.IsType<FailureOutputViewModel>(h.Page().Failure);

        Assert.Equal(("exit code -1", "沒有留下任何輸出。"), (failure.ExitCodeText, failure.NoOutputText));
    }

    [Fact]
    [Trait("AC", "failure-output.chat")]
    public void TheConversation_DoesNotSayThatItCouldNotStart()
    {
        using var h = new ChatHarness();
        h.Open(ChatHarness.SA, ChatHarness.A);
        h.Panel.Show(ChatHarness.A);
        h.Hub.Apply(new AgentSessionEnded(ChatHarness.SA, false, -1, "", ChatHarness.Now));

        var entry = h.Entries.Single(e => e.Kind == EntryKind.Failure);

        Assert.DoesNotContain("無法啟動", entry.Text, StringComparison.Ordinal);
        Assert.Equal("沒有留下任何輸出。", entry.NoOutputText);
    }
}
