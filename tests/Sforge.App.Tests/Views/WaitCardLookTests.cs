using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sforge.App.Core.Localization;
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

    // The card at a window of 800 and of 985 with the chat open, and at a wide one.
    public static TheoryData<double, bool, AppLocale> Cards
    {
        get
        {
            var cards = new TheoryData<double, bool, AppLocale>();
            foreach (var width in new double[] { 336, 447, 900 })
            {
                foreach (var isPr in new[] { true, false })
                {
                    cards.Add(width, isPr, AppLocale.TraditionalChinese);
                    cards.Add(width, isPr, AppLocale.English);
                }
            }

            return cards;
        }
    }

    // The bar must not come up over the option that was just picked, nor grow under the pointer that holds it.
    [Theory]
    [MemberData(nameof(Cards))]
    public void ACountdown_MovesNothing_AndShowsBothButtons(double width, bool isPr, AppLocale locale) => RunAt(width, isPr, locale, b =>
    {
        var before = Places(b);
        b.Click("DetailQuestionOption-q-0-1");
        AssertSame(before, Places(b));

        var bar = b["DetailQuestionCountdown-q"];
        Assert.Equal(50, bar.ActualHeight, 0.6);
        AssertWithin(b["DetailQuestionUndo-q"], bar);
        AssertWithin(b["DetailQuestionSendNow-q"], bar);
        Assert.True(b["DetailQuestionCountdownText-q"].ActualWidth > 80, "The text beside the buttons has no room.");
        Assert.Equal(isPr, b.Shows("DetailQuestionOpenPrButton-q"));

        ViewHost.Point(bar, true);
        Assert.True(b.Page.WaitCard.Countdown!.IsHeld);
        AssertSame(before, Places(b));

        b.Click("DetailQuestionUndo-q");
        AssertSame(before, Places(b));
    });

    [Theory]
    [InlineData(336)]
    [InlineData(447)]
    [InlineData(900)]
    public void ACountdown_OfALongOption_MovesNothing(double width) => RunAt(width, false, AppLocale.TraditionalChinese, b =>
    {
        var before = Places(b);
        b.Click("DetailQuestionOption-q-0-1");
        AssertSame(before, Places(b));
    }, string.Concat(Enumerable.Repeat("保留捲動位置與選取，只替換有變動的列。", 6)));

    [Theory]
    [MemberData(nameof(Cards))]
    public void TheAge_AndWhatElseWaits_MoveNothing(double width, bool isPr, AppLocale locale) => RunAt(width, isPr, locale, b =>
    {
        var before = Places(b);
        foreach (var minutes in new[] { 5, 54, 23 * 60 })
        {
            var age = b.Page.WaitCard.Item!.TimeText;
            b.Pass(minutes * 60);
            b.AskCommand("p");
            Assert.NotEqual(age, b.Page.WaitCard.Item!.TimeText);
            Assert.True(b.Shows("DetailWaitCardMoreText"));
            AssertSame(before, Places(b));

            b.Withdraw("p");
            Assert.False(b.Shows("DetailWaitCardMoreText"));
            AssertSame(before, Places(b));
        }
    });

    [Fact]
    public void TheTitle_TakesTheRoomThatNothingElseUses() => RunAt(447, false, AppLocale.TraditionalChinese, b =>
        Assert.InRange(b["DetailWaitCardTitleText"].ActualHeight, 1, 25));

    private static void RunAt(double width, bool isPr, AppLocale locale, Action<OneCardBench> test, string second = "更新整份清單") =>
        OneCardBench.Run(() => new OneCardBench(locale: locale), null, b =>
        {
            if (isPr)
            {
                AskPr(b);
            }
            else
            {
                b.Ask("q", Scope with { Options = [Scope.Options[0], new(second)] });
            }

            // The page has 24 on both sides of the card.
            var page = Assert.IsType<FrameworkElement>(PresentationSource.FromVisual(b[Frame]).RootVisual, exactMatch: false);
            (page.Width, page.Height) = (width + 48, 754);
            ViewHost.Drain();
            Assert.Equal(width, b[Frame].ActualWidth, 0.6);
            test(b);
        });

    // The options, the end of what scrolls, which is the top of the foot, and the tabs.
    private static double[] Places(OneCardBench b) =>
        [b.Top(Option), b.Top("DetailQuestionOption-q-0-1"), b.Top(Frame) + b[Frame].ActualHeight - Below(b), b.Top("DetailTab-Spec")];

    private static void AssertSame(double[] expected, double[] actual) =>
        Assert.All(expected.Zip(actual), p => Assert.Equal(p.First, p.Second, 0.6));

    private static void AssertWithin(FrameworkElement inner, FrameworkElement outer)
    {
        var bounds = inner.TransformToAncestor(outer).TransformBounds(new Rect(inner.RenderSize));
        Assert.True(new Rect(outer.RenderSize).Contains(bounds), $"{bounds} is not within {outer.RenderSize}.");
    }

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
