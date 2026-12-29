using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;
using static Sforge.App.Tests.Views.DetailLayout;

namespace Sforge.App.Tests.Views;

/// <summary>The tab strip and the 草圖 tab in a narrow window (narrow-window), at the widths of <see cref="DetailLayout"/>.</summary>
public sealed class NarrowSketchLayoutTests
{
    // The height below the title bar of the default window (800 high).
    private const double Height = 754;

    // The padding of the bars at the left and right.
    private const double Side = 24;

    public enum Bar
    {
        Waiting,
        NoSession,
        Accepted,
        Answered,
        Older,
    }

    public static TheoryData<Bar, AppLocale, double> Bars()
    {
        var bars = new TheoryData<Bar, AppLocale, double>();
        foreach (var bar in Enum.GetValues<Bar>())
        {
            foreach (var (locale, width) in Sizes())
            {
                bars.Add(bar, locale, width);
            }
        }

        return bars;
    }

    public static TheoryData<AppLocale, double> Windows()
    {
        var windows = new TheoryData<AppLocale, double>();
        foreach (var (locale, width) in Sizes())
        {
            windows.Add(locale, width);
        }

        return windows;
    }

    [Theory]
    [MemberData(nameof(Bars))]
    public void TheReviewBar_ShowsAllOfItsTextAndButtons_AndLeavesTheMockupRoom(Bar state, AppLocale locale, double width) => AppResources.Run(() =>
    {
        var page = Page(state, locale);
        var mockup = Assert.IsType<MockupViewModel>(page.Sketch.SelectedMockup);
        var view = Show(page, width, Height);

        foreach (var isOpen in new[] { false, true })
        {
            mockup.IsSummaryOpen = isOpen;
            view.UpdateLayout();

            var shown = AssertWhole(
                view, "MockupReviewBar", width,
                ["MockupReviewState", "MockupProposalToggle", "MockupOpenBrowser", "MockupNoSession", "MockupStartSession", "MockupFeedback", "MockupAccept"]);
            Assert.Equal(state switch { Bar.Waiting => 5, Bar.NoSession => 7, _ => 4 }, shown);
            var room = Bounds(Element(view, "MockupView"), view);
            Assert.True(room.Height >= (isOpen ? 64 : 110) && room.Bottom <= Height + 0.5, $"The mockup has {room}.");
        }

        Assert.True(Bounds(Element(view, "MockupProposalText"), view).Height > 10, "The note does not show.");
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public void TheSelectedTab_IsWholeInTheStrip(AppLocale locale, double width) => AppResources.Run(() =>
    {
        var (page, s) = Arrange(Bar.Waiting, locale);
        page.SelectTabCommand.Execute(DetailTab.Summary);
        var view = Show(page, width, Height);
        Settle(view);

        // 前往審查 above the page.
        s.H.Stage(page, locale: locale).Go();
        AssertInStrip(view, DetailTab.Sketch);

        foreach (var tab in new[] { DetailTab.Summary, DetailTab.Checks, DetailTab.Spec, DetailTab.Sketch })
        {
            page.SelectTabCommand.Execute(tab);
            AssertInStrip(view, tab);
        }

        // The window gets narrower while the last tab is selected.
        Place(view, Default, Height);
        Settle(view);
        Place(view, width, Height);
        AssertInStrip(view, DetailTab.Sketch);
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public void TheSketchStrip_StaysOneRow_AndShowsTheSelectedPill(AppLocale locale, double width) => AppResources.Run(() =>
    {
        // One sketch fits at the default window size.
        var row = Element(Show(Page(Bar.Waiting, locale, sketches: 1), Default, Height), "SketchStrip").ActualHeight;
        var page = Page(Bar.Waiting, locale);
        var view = Show(page, width, Height);
        var ids = page.Sketch.Mockups.Select(m => "MockupChip-" + m.Version).Concat(page.Sketch.Sketches.Select(c => "SketchChip-" + c.Number)).ToList();

        foreach (var id in ids.Append(ids[0]))
        {
            var chip = Assert.IsType<Button>(Element(view, id));
            chip.Command.Execute(chip.CommandParameter);
            Settle(view);

            Assert.Equal(row, Element(view, "SketchStrip").ActualHeight, 1);
            var (enlarge, pills, box) = (Bounds(Element(view, "SketchFocusToggle"), view), Bounds(Element(view, "SketchPills"), view), Bounds(chip, view));
            Assert.Equal(box.Height, enlarge.Height, 1);
            Assert.True(enlarge.Right <= width - Side + 0.5, "放大畫面 is cut.");
            Assert.True(Holds(pills, box), $"{id} {box} is cut by {pills}.");
        }
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public void TheSendRow_LeavesTheNoteAUsableWidth_AndShowsItsButtons(AppLocale locale, double width) => AppResources.Run(() =>
    {
        foreach (var state in new[] { Bar.Waiting, Bar.NoSession })
        {
            var page = Page(state, locale);
            Draft(page);
            var view = Show(page, width, Height);

            var (note, count, discard, send) = (At("SketchNote"), At("SketchCountText"), At("SketchDiscard"), At("SketchSend"));
            Assert.True(note.Width >= 155, $"The note is {note.Width} wide.");
            Assert.All(new[] { note, count, discard, send }, b => Assert.True(b.Left >= Side - 0.5 && b.Right <= width - Side + 0.5 && b.Bottom <= Height, $"{b} is cut."));
            Assert.False(Overlap(note, discard) || Overlap(count, send) || Overlap(discard, send) || Overlap(note, count));
            Assert.Equal(width == Default, Math.Abs(note.Top - send.Top) < 10);
            Assert.True(At("SketchCanvas").Height >= 64, $"The canvas is {At("SketchCanvas")}.");

            Rect At(string id) => Bounds(Element(view, id), view);
        }
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public void TheBarOfASentSketch_ShowsTheState_AndTheCopyButton(AppLocale locale, double width) => AppResources.Run(() =>
    {
        var page = Page(Bar.Waiting, locale);
        var editor = Draft(page);
        editor.Note = string.Concat(Enumerable.Repeat("filters above the list, bulk actions on the right ", 6));
        editor.SendCommand.Execute(null);
        var view = Show(page, width, Height);

        var (state, note, copy) = (At("SketchStatusText"), At("SketchSentNote"), At("SketchDuplicate"));
        Assert.True(((TextBlock)Element(view, "SketchStatusText")).ActualHeight < 20, "The state wraps.");
        Assert.All(new[] { state, note, copy }, b => Assert.True(b.Left >= Side - 0.5 && b.Right <= width - Side + 0.5 && b.Bottom <= Height, $"{b} is cut."));
        Assert.False(Overlap(state, copy) || Overlap(state, note) || Overlap(note, copy));
        Assert.True(At("SketchCanvas").Height >= 120, $"The canvas is {At("SketchCanvas")}.");

        Rect At(string id) => Bounds(Element(view, id), view);
    });

    // Every shown part of the bar lies whole inside its padding, is not trimmed, and covers no other part. The number of them.
    private static int AssertWhole(WorkspaceDetailView view, string barId, double width, string[] ids)
    {
        var bar = Bounds(Element(view, barId), view);
        var parts = ids.Select(id => Find(view, id)).OfType<FrameworkElement>().ToList();
        Assert.All(parts, part =>
        {
            var (id, box) = (AutomationProperties.GetAutomationId(part), Bounds(part, view));
            Assert.True(box.Left >= Side - 0.5 && box.Right <= width - Side + 0.5 && box.Top >= bar.Top && box.Bottom <= bar.Bottom, $"{id} {box} lies outside the bar {bar}.");
            Assert.True(LayoutInformation.GetLayoutClip(part) is null, $"{id} is cut.");
        });
        var boxes = parts.Select(p => Bounds(p, view)).ToList();
        Assert.DoesNotContain(boxes, a => boxes.Any(b => a != b && Overlap(a, b)));
        return parts.Count;
    }

    private static void AssertInStrip(WorkspaceDetailView view, DetailTab tab)
    {
        Settle(view);
        var (strip, label) = (Bounds(Element(view, "DetailTabs"), view), Bounds(Element(view, "DetailTab-" + tab), view));
        Assert.True(Holds(strip, label), $"{tab} {label} is cut by the strip {strip}.");
    }

    private static bool Holds(Rect outer, Rect inner) => inner.Left >= outer.Left - 0.5 && inner.Right <= outer.Right + 0.5;

    // Runs what the view put off until after layout.
    private static void Settle(WorkspaceDetailView view)
    {
        view.UpdateLayout();
        view.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
        view.UpdateLayout();
    }

    private static SketchEditorViewModel Draft(WorkspaceDetailViewModel page)
    {
        page.Sketch.SelectSketchCommand.Execute(page.Sketch.Sketches[^1]);
        return Assert.IsType<SketchEditorViewModel>(page.Sketch.SelectedSketch);
    }

    // The 草圖 tab of a workshop with an open question and a waiting spec: mockup v3 in the given state (or v2 shown), and drafts.
    private static WorkspaceDetailViewModel Page(Bar state, AppLocale locale, int sketches = 4) => Arrange(state, locale, sketches).Page;

    private static (WorkspaceDetailViewModel Page, StopHarness Harness) Arrange(Bar state, AppLocale locale, int sketches = 4)
    {
        const string summary = "The filter bar is above the list now, and the bulk actions are on its right.";
        var s = new StopHarness();
        s.Stops.Write(Worktree, MockupStop(1), MockupStop(2) with { Summary = summary }, MockupStop(3) with { Summary = summary }, SpecFinal());
        if (state is Bar.Accepted or Bar.Answered)
        {
            var answer = state == Bar.Accepted ? ReviewStopAnswerState.Accepted : ReviewStopAnswerState.Feedback;
            s.Stops.Append(Worktree, new ReviewStopAnswer("mockup-v3", answer, state == Bar.Answered ? 1 : null, null, Now));
        }

        s.Workspace(
            Req("The goal", [NeededDecision("render-tech", "stay WPF", "why")], [NeededCase("a.needed")], [Open("a", "Which one?")]),
            session: state != Bar.NoSession);
        var page = Create(s, locale);
        page.Open(Id);
        page.SelectTabCommand.Execute(DetailTab.Sketch);
        for (var i = 0; i < sketches; i++)
        {
            page.Sketch.NewSketchCommand.Execute(null);
            var editor = Assert.IsType<SketchEditorViewModel>(page.Sketch.SelectedSketch);
            editor.AddBox(0, 0, 1280, 720);
            editor.AddBox(32, 32, 320, 192);
        }

        page.Sketch.SelectMockupCommand.Execute(page.Sketch.Mockups[state == Bar.Older ? 1 : 2]);
        return (page, s);
    }

    private static IEnumerable<(AppLocale Locale, double Width)> Sizes() =>
        from locale in new[] { AppLocale.TraditionalChinese, AppLocale.English }
        from width in new[] { Smallest, Narrow, Default }
        select (locale, width);
}
