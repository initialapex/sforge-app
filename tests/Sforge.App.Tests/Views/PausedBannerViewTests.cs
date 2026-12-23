using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The banner of a stopped agent and of answers that were not taken, in the real view.</summary>
public sealed class PausedBannerViewTests
{
    private readonly StopHarness _s = new();

    private void Turn(string text)
    {
        _s.Hub.Apply(new MessageSent(StopHarness.S1, "go", _s.Time.GetUtcNow()));
        _s.Hub.Apply(new ChatEventReceived(new AssistantText(StopHarness.S1, text), _s.Time.GetUtcNow()));
        _s.Hub.Apply(new ChatEventReceived(new TurnCompleted(StopHarness.S1, "success", false, text, 0.1m, 0.1m), _s.Time.GetUtcNow()));
    }

    private WorkspaceDetailViewModel Paused(string text, AppLocale locale = AppLocale.TraditionalChinese)
    {
        _s.Workspace(Req());
        Turn(text);
        var page = DetailLayout.Create(_s, locale);
        page.Open(StopHarness.Id);
        return page;
    }

    // The mouse goes down on the element itself, as over the empty part of a strip.
    private static void Press(FrameworkElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

    private static FrameworkElement StripOf(DependencyObject view, string automationId)
    {
        DependencyObject? at = DetailLayout.Element(view, automationId);
        while (at is not Border { CornerRadius.TopLeft: 8, Padding: var padding } border || (padding.Left != 12 && border.Background != System.Windows.Media.Brushes.Transparent))
        {
            at = System.Windows.Media.VisualTreeHelper.GetParent(at!);
        }

        return (FrameworkElement)at;
    }

    [Fact]
    public void AClickInAStrip_DoesNotRunTheBannersButton_AndOneOnTheMessageDoes() => AppResources.Run(() =>
    {
        var page = Paused("One.\nTwo.\nThree.\nFour?");
        var view = DetailLayout.Show(page, DetailLayout.Default);

        Press(StripOf(view, "DetailPausedText"));
        Press(DetailLayout.Element(view, "DetailPausedText"));
        Press(StripOf(view, "DetailPausedReply"));
        Assert.Empty(_s.Chat.Shown);

        Press(DetailLayout.Element(view, "NowText"));
        Assert.Single(_s.Chat.Shown);
    });

    [Fact]
    public void TheText_FoldsToItsEnd_OpensToAtMost240_AndHasNoToggleWhenNothingIsCut() => AppResources.Run(() =>
    {
        var page = Paused(string.Join("\n\n", Enumerable.Range(1, 60).Select(i => $"Line {i}.")));
        var view = DetailLayout.Show(page, DetailLayout.Default);
        var text = (TextBlock)DetailLayout.Element(view, "DetailPausedText");
        Assert.DoesNotContain("Line 57.", text.Text, StringComparison.Ordinal);
        Assert.Contains("Line 60.", text.Text, StringComparison.Ordinal);

        page.Paused!.ToggleCommand.Execute(null);
        DetailLayout.Place(view, DetailLayout.Default, 1400);

        Assert.StartsWith("Line 1.", text.Text, StringComparison.Ordinal);
        var scroller = (ScrollViewer)System.Windows.Media.VisualTreeHelper.GetParent(System.Windows.Media.VisualTreeHelper.GetParent(System.Windows.Media.VisualTreeHelper.GetParent(text)));
        Assert.Equal((240, true), (scroller.ActualHeight, scroller.Focusable));

        Turn("Only this?");
        DetailLayout.Place(view, DetailLayout.Default, 1401);
        Assert.Null(DetailLayout.Find(view, "DetailPausedToggle"));
    });

    [Fact]
    public void WithoutAStop_NothingOfItShows() => AppResources.Run(() =>
    {
        _s.Workspace(Req());
        var page = DetailLayout.Create(_s, AppLocale.TraditionalChinese);
        page.Open(StopHarness.Id);

        var view = DetailLayout.Show(page, DetailLayout.Default);

        string[] ids = ["DetailPausedText", "DetailPausedToggle", "DetailPausedReply", "DetailPausedSend", "DetailPausedError", "DetailSentCount", "DetailNotTaken", "DetailResend", "DetailResendError"];
        Assert.All(ids, id => Assert.Null(DetailLayout.Find(view, id)));
    });

    [Theory]
    [InlineData(DetailLayout.Smallest, AppLocale.TraditionalChinese)]
    [InlineData(DetailLayout.Smallest, AppLocale.English)]
    [InlineData(DetailLayout.Narrow, AppLocale.English)]
    [InlineData(DetailLayout.Default, AppLocale.English)]
    public void NothingIsCutOrOverlaps(double width, AppLocale locale) => AppResources.Run(() =>
    {
        var page = Paused("One long line that needs more than the width of the smallest window to show.\nTwo.\nThree.\nFour?", locale);
        page.Paused!.ReplyText = "A reply";
        var view = DetailLayout.Show(page, width);
        Check(view, "DetailPausedText", "DetailPausedToggle", "DetailPausedReply", "DetailPausedSend", "DetailBannerAction", "DetailDismiss");

        // The same page with answers that the agent did not take.
        _s.Reread(Req(open: [Open("a"), Open("b")]));
        foreach (var card in page.OpenGroup!.Cards)
        {
            card.Options[1].IsSelected = true;
        }

        page.Review.SubmitCommand.Execute(null);
        page.Review.ConfirmSubmitCommand.Execute(null);
        Turn("Done.");
        page.SelectedTab = DetailTab.Spec;
        DetailLayout.Place(view, width, 1401);
        Check(view, "DetailNotTaken", "DetailResend", "DetailBannerAction");
        Check(view, "InboxCardState-w1-a");

        static void Check(WorkspaceDetailView view, params string[] ids)
        {
            var bounds = ids.Select(id => (Id: id, Rect: DetailLayout.Bounds(DetailLayout.Element(view, id), view))).ToList();
            Assert.All(bounds, b => Assert.True(b.Rect.Left >= 0 && b.Rect.Right <= view.ActualWidth && b.Rect is { Width: > 0, Height: > 0 }, $"{b.Id} {b.Rect} in {view.ActualWidth}"));
            Assert.All(bounds, a => Assert.All(bounds.Where(b => b.Id != a.Id), b => Assert.False(DetailLayout.Overlap(a.Rect, b.Rect), $"{a.Id} {a.Rect} over {b.Id} {b.Rect}")));
        }
    });
}
