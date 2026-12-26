using Sforge.App.Core.Bridge;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.Views;

/// <summary>A press on the chat's line of a question goes to the card on the left, on any tab (focus-map).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class ChatPanelLeftFocusTests
{
    [Theory]
    [InlineData(DetailTab.Summary)]
    [InlineData(DetailTab.Spec)]
    public void ThePressOnTheLine_GivesTheFocusToTheFirstOption(DetailTab tab) => OneCardBench.Run(() => new OneCardBench(), null, b =>
    {
        b.Panel.Show("w1");
        b.Ask("q", Scope, Notice);
        b.Page.SelectedTab = tab;
        ViewHost.Drain();

        b.Web.Receive(new AskLeftMessage("another"));
        ViewHost.Drain();
        Assert.Null(ViewHost.Focused);

        b.Web.Receive(new AskLeftMessage("q"));
        ViewHost.Drain();
        Assert.Equal("DetailQuestionOption-q-0-0", ViewHost.Focused);
        Assert.Equal(tab, b.Page.SelectedTab);
    });

    [Fact]
    public void ADetailPageThatDoesNotShow_LeavesTheChatItsCard() => OneCardBench.Run(() => new OneCardBench(), null, b =>
    {
        b.Panel.Show("w1");
        b.Ask("q", Scope);
        Assert.NotNull(b.ChatEntry("q").Ask!.LeftText);

        b.Page.IsShown = false;
        Assert.Null(b.ChatEntry("q").Ask!.LeftText);

        b.Page.IsShown = true;
        Assert.NotNull(b.ChatEntry("q").Ask!.LeftText);
    });
}
