using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.Views;

/// <summary>The frame of the card of what waits: its tint, its primary button, and how much of it is left for its content (mockup-v2).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class WaitCardLookTests
{
    private const string Frame = "DetailWaitCard";
    private const string Option = "DetailQuestionOption-q-0-0";

    private static void Run(Action<OneCardBench> test) => OneCardBench.Run(() => new OneCardBench(), null, test);

    [Fact]
    public void OpenPr_IsThePrimaryButton() => Run(b =>
    {
        AskPr(b);
        var primary = Assert.IsType<SolidColorBrush>(b["DetailQuestionOpenPrButton-q"].FindResource("MaterialDesign.Brush.Primary")).Color;
        Assert.Equal(primary, Assert.IsType<SolidColorBrush>(Assert.IsType<Button>(b["DetailQuestionOpenPrButton-q"]).Background).Color);
    });

    // What is below the content is one row of buttons and its margins; the countdown and the hint of an early press take
    // no more, so the options keep the room that they had.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BelowTheContent_IsOneRow_AlsoWhileTheAnswerCountsDown(bool isPr) => Run(b =>
    {
        if (isPr)
        {
            AskPr(b);
        }
        else
        {
            b.Ask("q", Scope);
        }

        var below = Below(b);
        Assert.InRange(below, 36, 68);

        b.Click(Option);
        Assert.True(b.Shows("DetailQuestionCountdown-q"));
        Assert.Equal(below, Below(b), 0.6);
        Assert.Equal(isPr, b.Shows("DetailQuestionOpenPrButton-q"));
    });

    // A merge that asks for its second step cannot count down, so nothing is kept free for the countdown under its panel.
    [Fact]
    public void TheMergeConfirm_HasNoEmptyRowUnderIt() => Run(b =>
    {
        b.Ask(Card(OneCardBench.S, "q", "Merge", "Merge it now?", "合併", "先不要"));
        b.Click(Option);

        var panel = b["DetailQuestionConfirmPanel-q"];
        Assert.True(b.Shows("DetailQuestionConfirmPanel-q"));
        var end = panel.TransformToAncestor(b[Frame]).Transform(new Point(0, panel.ActualHeight)).Y;
        Assert.InRange(b[Frame].ActualHeight - end, 0, 20);
    });

    [Theory]
    [InlineData(PermissionRisk.Normal, "App.Brush.AttentionBackground", "App.Brush.Attention")]
    [InlineData(PermissionRisk.Risky, "App.Brush.ErrorBackground", "App.Brush.Error")]
    public void TheFrame_HasTheTintOfWhatWaits_AndTheContentHasNot(PermissionRisk risk, string tint, string edge) => Run(b =>
    {
        b.AskCommand("p", risk);

        var frame = OneCardBench.Shown(b[Frame]).OfType<Border>().First();
        Assert.Same(frame.FindResource(tint), frame.Background);
        Assert.Same(frame.FindResource(edge), frame.BorderBrush);
        var content = Assert.IsType<Border>(VisualTreeHelper.GetParent(ScrollerOf(b["DetailPermissionCommand-p"])));
        Assert.Same(frame.FindResource("App.Brush.Surface"), content.Background);
    });

    private static void AskPr(OneCardBench b) =>
        b.Ask(Card(OneCardBench.S, "q", "PR", "PR is open: https://github.com/o/r/pull/62. Merged?", "已合併，結案", "要再改"));

    // From the end of what scrolls to the end of the card.
    private static double Below(OneCardBench b)
    {
        var scroller = ScrollerOf(b[Option]);
        return b[Frame].ActualHeight - scroller.TransformToAncestor(b[Frame]).Transform(new Point(0, scroller.ActualHeight)).Y;
    }

    private static ScrollViewer ScrollerOf(DependencyObject element)
    {
        var at = element;
        while (at is not ScrollViewer { Name: not "PART_ContentHost" })
        {
            at = VisualTreeHelper.GetParent(at);
        }

        return (ScrollViewer)at;
    }
}
