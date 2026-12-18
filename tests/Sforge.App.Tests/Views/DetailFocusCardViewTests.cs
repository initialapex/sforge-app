using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.Views;

/// <summary>
/// 到卡片 in the real view (workshop-answer-design: "scrolls the card into view"): with 概要 scrolled to its end, the
/// banner's button from 規格 brings the whole card back, its top (the kind and the question) first.
/// </summary>
public sealed class DetailFocusCardViewTests
{
    private static readonly Guid S = Guid.Parse("aaaaaaaa-5555-5555-5555-555555555555");

    [Fact]
    [Trait("AC", "answer.banner-to-card")]
    public void 到卡片_From規格_ShowsTheCardsTop_After概要WasScrolledToItsEnd() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var h = new DetailHarness();
        h.List(Ws("w1", "pr", AgentActivity.Waiting, Now));
        var steps = Enumerable.Range(1, 30).Select(i => Step(i.ToString(System.Globalization.CultureInfo.InvariantCulture), "todo")).ToList();
        h.Read("w1", Req(goal: string.Join("\n\n", Enumerable.Repeat("A long goal line that takes room.", 20)), steps: steps), Verify());
        h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        h.Hub.Apply(new PermissionRequested(PrCardAsk(S, "pr1"), Now));
        var page = new WorkspaceDetailViewModel(
            h.Hub, h.Details, h.Navigation, h.Folders, h.Terminal, new Localizer(AppLocale.TraditionalChinese), h.Time, null,
            null, null, h.Notifications, h.Motion, null, null, new FakeLinkOpener(), null, h.Sessions);
        page.Open("w1");
        var view = new WorkspaceDetailView { DataContext = page };
        var window = new Window
        {
            Content = view,
            Width = 900,
            Height = 500,
            Left = -20000,
            Top = -20000,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
        };
        window.Show();
        try
        {
            var scroller = (ScrollViewer)view.FindName("Scroller");
            Settle();
            scroller.ScrollToEnd();
            Settle();
            var card = Find(view, "DetailQuestion-pr1");
            Assert.True(TopIn(scroller, card) < 0, "概要 is not scrolled past the card; the test needs a longer page.");

            page.SelectedTab = DetailTab.Spec;
            Settle();
            page.RunBannerActionCommand.Execute(null);
            Settle();

            var kind = Find(view, "DetailQuestionKind-pr1");
            Assert.Equal(DetailTab.Summary, page.SelectedTab);
            Assert.InRange(TopIn(scroller, kind), 0, scroller.ViewportHeight);
            Assert.InRange(TopIn(scroller, card), 0, scroller.ViewportHeight);
        }
        finally
        {
            window.Close();
        }
    });

    // Runs every queued dispatcher operation down to the idle ones, the deferred focus and scroll included.
    private static void Settle()
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ContextIdle, () => { });
        }
    }

    private static double TopIn(ScrollViewer scroller, FrameworkElement element) =>
        element.TransformToAncestor(scroller).Transform(new Point(0, 0)).Y;

    private static FrameworkElement Find(DependencyObject root, string automationId) =>
        Descendants(root).OfType<FrameworkElement>().FirstOrDefault(e => AutomationProperties.GetAutomationId(e) == automationId && e.IsVisible)
        ?? throw new Xunit.Sdk.XunitException(automationId + " is not shown.");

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
