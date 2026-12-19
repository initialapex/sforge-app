using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;

namespace Sforge.App.Tests.Views;

/// <summary>
/// Lays the detail view out without a window and measures it. The widths are what the view gets beside the rail and the
/// open chat panel: 304 in the smallest window (800), 489 at 985, 784 at the default 1280.
/// </summary>
internal static class DetailLayout
{
    public const double Smallest = 304;
    public const double Narrow = 489;
    public const double Default = 784;

    /// <summary>The detail page of <paramref name="s"/> in <paramref name="locale"/>, not opened yet.</summary>
    public static WorkspaceDetailViewModel Create(StopHarness s, AppLocale locale) =>
        new(
            s.Hub, s.H.Details, s.H.Navigation, s.H.Folders, s.H.Terminal, new Localizer(locale), s.H.Time, s.Chat, null, s.Conversations, s.H.Notifications, null,
            s.Archive, s.Files, new FakeLinkOpener(), s.Reviews, s.H.Sessions, stops: s.Stops, sketches: s.Sketches, renderer: s.Renderer);

    public static WorkspaceDetailView Show(WorkspaceDetailViewModel page, double width, double height = 1400)
    {
        ViewLoadTests.EnsureAppResources();
        var view = new WorkspaceDetailView { DataContext = page, FontFamily = (FontFamily)Application.Current.FindResource("App.Font") };
        Place(view, width, height);
        return view;
    }

    /// <summary>Gives <paramref name="view"/> another size, as a resized window does.</summary>
    public static void Place(WorkspaceDetailView view, double width, double height)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
    }

    public static bool Overlap(Rect a, Rect b)
    {
        a.Intersect(b);
        return !a.IsEmpty && a.Width > 0.5 && a.Height > 0.5;
    }

    public static FrameworkElement Element(DependencyObject root, string automationId) =>
        Find(root, automationId) ?? throw new Xunit.Sdk.XunitException($"{automationId} is not shown.");

    public static FrameworkElement? Find(DependencyObject root, string automationId) =>
        Descendants(root).OfType<FrameworkElement>().SingleOrDefault(e => AutomationProperties.GetAutomationId(e) == automationId && IsShown(e));

    // IsVisible is false without a window, so the Visibility of the element and its parents says it.
    public static bool IsShown(FrameworkElement element)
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

    public static Rect Bounds(FrameworkElement element, Visual root) =>
        element.TransformToAncestor(root).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

    public static IEnumerable<DependencyObject> Descendants(DependencyObject root)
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
