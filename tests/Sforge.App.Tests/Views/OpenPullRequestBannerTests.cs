using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.Views;

/// <summary>已合併，請 lead 收尾 in the banner: a send beside another agent asks first, and the focus does not get lost with the button.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class OpenPullRequestBannerTests
{
    private const string Merged = "DetailMergedButton";

    private static void Run(Action<OneCardBench> test) => OneCardBench.Run(
        () => new OneCardBench("pr"),
        b =>
        {
            b.Work();
            b.Hub.Apply(new PermissionRequested(Card(OneCardBench.S, "r", "PR", "PR is open: https://github.com/o/r/pull/62. Merged?", "已合併，結案", "要再改"), b.Time));
            b.Hub.Apply(new PermissionResolved("r", b.Time) { Answer = PermissionAnswer.AllowOnce });
            b.EndTurn();
        },
        test);

    [Fact]
    public void TheButtonGoesWithTheFocusOnIt_AndTheBannersTitleGetsIt() => Run(b =>
    {
        b[Merged].Focus();
        b.Click(Merged);
        b.Work();
        ViewHost.Drain();

        Assert.False(b.Shows(Merged));
        Assert.Equal("NowText", ViewHost.Focused);
    });

    [Fact]
    public void WhenAnotherAgentMayBeAtWork_TheFirstPressOnlyAsks() => Run(b =>
    {
        // The list may be of the app's own agent, which is gone: the warning costs one press, two agents cost more.
        b.H.List(Ws("w1", "pr", AgentActivity.Running, b.Time.AddMinutes(-1)));
        b.Hub.Apply(new AgentSessionEnded(OneCardBench.S, true, 0, null, b.Time));
        ViewHost.Drain();

        b.Click(Merged);
        Assert.Empty(b.Conversations.Sent);
        Assert.True(b.Shows("DetailMergedError"));

        b.Click(Merged);
        Assert.Single(b.Conversations.Sent);
        Assert.False(b.Shows("DetailMergedError"));
    });
}
