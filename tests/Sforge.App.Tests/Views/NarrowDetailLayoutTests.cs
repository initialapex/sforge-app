using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.Views;

/// <summary>
/// The header, the stop row of the 規格 tab and the toolbar of the 草圖 tab in a narrow window (spec-review-layout, canvas-matches-png).
/// The widths are what the detail view gets beside the rail and the open chat panel: 304 in the smallest window (800),
/// 489 at 985, 784 at the default 1280.
/// </summary>
public sealed class NarrowDetailLayoutTests
{
    private const double Smallest = 304;
    private const double Narrow = 489;
    private const double Default = 784;

    private static readonly string[] StopRowParts =
        ["SpecReviewPrompt", "SpecApproveState", "LowConfidenceNext", "SpecApproveBlocked", "SpecApproveBlockedLink", "SpecApprove"];

    public enum StopState
    {
        Free,
        Draft,
        OpenQuestion,
        SentAnswer,
        NoSession,
        Approved,
        Reviewed,
        Mid,
    }

    public static TheoryData<StopState, AppLocale, double> Rows()
    {
        var rows = new TheoryData<StopState, AppLocale, double>();
        foreach (var state in Enum.GetValues<StopState>())
        {
            foreach (var locale in new[] { AppLocale.TraditionalChinese, AppLocale.English })
            {
                foreach (var width in new[] { Smallest, Narrow, Default })
                {
                    rows.Add(state, locale, width);
                }
            }
        }

        return rows;
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void TheStopRow_StaysLow_AndShowsAllOfItsTextAndButtons(StopState state, AppLocale locale, double width) => AppResources.Run(() =>
    {
        var view = Show(Page(state, locale), width);

        var row = Bounds(Element(view, "SpecReviewStop"), view);
        Assert.True(row.Height < 280, $"The stop row is {row.Height} high.");
        var parts = StopRowParts.Select(id => Find(view, id)).OfType<FrameworkElement>().ToList();
        Assert.Equal(state is StopState.Approved or StopState.Reviewed ? 1 : state is StopState.Free or StopState.Mid ? 3 : 4, parts.Count);
        Assert.All(parts, part =>
        {
            var box = Bounds(part, view);
            Assert.True(row.Contains(box), $"{AutomationProperties.GetAutomationId(part)} {box} lies outside the row {row}.");
            Assert.True(LayoutInformation.GetLayoutClip(part) is null, $"{AutomationProperties.GetAutomationId(part)} is cut.");
        });
        var boxes = parts.Select(p => Bounds(p, view)).ToList();
        Assert.DoesNotContain(boxes, a => boxes.Any(b => a != b && Overlap(a, b)));
    });

    // 754 is the height below the title bar of the default 800 window; 454 that of the smallest one (500).
    [Theory]
    [InlineData(AppLocale.TraditionalChinese, Smallest, 754)]
    [InlineData(AppLocale.English, Smallest, 754)]
    [InlineData(AppLocale.English, Smallest, 454)]
    [InlineData(AppLocale.English, Default, 454)]
    public void TheHeader_LeavesRoomForTheSpec_AndShowsItsButtons(AppLocale locale, double width, double height) => AppResources.Run(() =>
    {
        var view = Show(Page(StopState.Draft, locale), width, height);

        var content = Bounds((FrameworkElement)view.FindName("Scroller"), view);
        Assert.True(content.Height >= 80 && content.Bottom <= height, $"The spec has {content}.");
        Assert.True(Bounds(Element(view, "DetailTitle"), view).Height < 60, "The title is a narrow column.");
        Assert.True(Bounds(Element(view, "DetailBanner"), view).Height < 200, "The banner's text is a narrow column.");
        foreach (var id in new[] { "DetailOpenFolder", "DetailOpenTerminal", "DetailAbandon", "DetailBannerAction" })
        {
            Assert.True(Bounds(Element(view, id), view).Right <= width - 24 + 0.5, $"{id} is cut on the right.");
        }
    });

    [Theory]
    [InlineData(AppLocale.TraditionalChinese, Smallest)]
    [InlineData(AppLocale.English, Smallest)]
    [InlineData(AppLocale.TraditionalChinese, Narrow)]
    [InlineData(AppLocale.English, Narrow)]
    [InlineData(AppLocale.TraditionalChinese, Default)]
    [InlineData(AppLocale.English, Default)]
    public void SelectingABox_KeepsTheToolbarAndTheCanvas_AndShowsTheSize(AppLocale locale, double width) => AppResources.Run(() =>
    {
        var page = Page(StopState.Free, locale);
        page.SelectTabCommand.Execute(DetailTab.Sketch);
        var editor = Assert.IsType<SketchEditorViewModel>(page.Sketch.SelectedSketch);
        editor.IsGridOn = false;
        var parent = editor.AddBox(0, 0, 1280, 720);
        editor.SetLabel(parent, "the whole window of the program");
        var box = editor.AddBox(32, 32, 320, 192);
        editor.SetLabel(box, "a list with a rather long label");
        editor.Select(null);
        var view = Show(page, width);
        var (toolbar, canvas) = (Bounds(Element(view, "SketchToolbar"), view), Bounds(Element(view, "SketchCanvas"), view));

        foreach (var (id, size) in new[] { (parent, "1280×720"), (box, "320×192") })
        {
            editor.Select(id);
            view.UpdateLayout();

            Assert.Equal(toolbar, Bounds(Element(view, "SketchToolbar"), view));
            Assert.Equal(canvas, Bounds(Element(view, "SketchCanvas"), view));
            var selection = Element(view, "SketchSelectionText");
            Assert.Equal(editor.SelectionText, AutomationProperties.GetName(selection));
            var detail = Assert.Single(Descendants(selection).OfType<TextBlock>(), t => t.Text.StartsWith(size, StringComparison.Ordinal));
            var room = new FormattedText(
                size + "…", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(detail.FontFamily, detail.FontStyle, detail.FontWeight, detail.FontStretch), detail.FontSize, Brushes.Black, 1).Width;
            Assert.True(detail.ActualWidth >= room, $"{size} needs {room}, it has {detail.ActualWidth}.");
            Assert.True(Bounds(detail, view).Right <= width - 24 + 0.5, "The size lies outside the toolbar.");
        }

        // What does not fit is reached by scrolling, not cut off for good.
        var tools = Assert.IsType<SidewaysScrollViewer>(Element(view, "SketchTools"));
        tools.ScrollToRightEnd();
        view.UpdateLayout();
        Assert.True(Bounds(tools, view).Contains(Bounds(Element(view, "SketchClear"), view)), "清除 cannot be reached.");
    });

    private static WorkspaceDetailViewModel Page(StopState state, AppLocale locale)
    {
        var s = new StopHarness();
        s.Stops.Write(Worktree, state == StopState.Mid ? SpecMid() : SpecFinal());
        if (state is StopState.Approved or StopState.Reviewed)
        {
            var answer = state == StopState.Approved ? ReviewStopAnswerState.Approved : ReviewStopAnswerState.Reviewed;
            s.Stops.Append(Worktree, new ReviewStopAnswer("spec-final", answer, null, 1, Now));
        }

        var open = state is StopState.OpenQuestion or StopState.SentAnswer ? new[] { Open("a", "Which one?") } : [];
        s.Workspace(
            Req("The goal", [NeededDecision("render-tech", "stay WPF", "why")], [NeededCase("a.needed")], open),
            session: state != StopState.NoSession);
        var h = s.H;
        var page = new WorkspaceDetailViewModel(
            s.Hub, h.Details, h.Navigation, h.Folders, h.Terminal, new Localizer(locale), h.Time, s.Chat, null, s.Conversations, h.Notifications, null,
            s.Archive, s.Files, new FakeLinkOpener(), s.Reviews, h.Sessions, stops: s.Stops, sketches: s.Sketches, renderer: s.Renderer);
        page.Open(Id);
        page.SelectTabCommand.Execute(DetailTab.Spec);
        if (state == StopState.SentAnswer)
        {
            s.Hub.Apply(new DraftSent(Id, new Dictionary<string, CardAnswer> { ["a"] = new(0, null) }, Now));
        }
        else if (state == StopState.Draft)
        {
            var line = page.Review.Lines.First(l => l.IsLowConfidence);
            line.StartCommentCommand.Execute(null);
            line.NewText = "why?";
            line.AddCommentCommand.Execute(null);
        }

        return page;
    }

    private static WorkspaceDetailView Show(WorkspaceDetailViewModel page, double width, double height = 1400)
    {
        ViewLoadTests.EnsureAppResources();
        var view = new WorkspaceDetailView { DataContext = page, FontFamily = (FontFamily)Application.Current.FindResource("App.Font") };
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
        return view;
    }

    private static bool Overlap(Rect a, Rect b)
    {
        a.Intersect(b);
        return !a.IsEmpty && a.Width > 0.5 && a.Height > 0.5;
    }

    private static FrameworkElement Element(DependencyObject root, string automationId) =>
        Find(root, automationId) ?? throw new Xunit.Sdk.XunitException($"{automationId} is not shown.");

    private static FrameworkElement? Find(DependencyObject root, string automationId) =>
        Descendants(root).OfType<FrameworkElement>().SingleOrDefault(e => AutomationProperties.GetAutomationId(e) == automationId && IsShown(e));

    // IsVisible is false without a window, so the Visibility of the element and its parents says it.
    private static bool IsShown(FrameworkElement element)
    {
        for (DependencyObject? e = element; e is not null; e = VisualTreeHelper.GetParent(e))
        {
            if (e is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static Rect Bounds(FrameworkElement element, Visual root) =>
        element.TransformToAncestor(root).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}
