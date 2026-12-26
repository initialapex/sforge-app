using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>No text of a row of 總覽 is cut by the buttons beside it (answer-in-place.look).</summary>
public sealed class OverviewRowTextTests
{
    // The width that the page has beside its scroll bar in a window of 1280, 985 and 800.
    public static TheoryData<AppLocale, double> Widths => new()
    {
        { AppLocale.TraditionalChinese, 1168 }, { AppLocale.TraditionalChinese, 873 }, { AppLocale.TraditionalChinese, 688 },
        { AppLocale.English, 1168 }, { AppLocale.English, 873 }, { AppLocale.English, 688 },
    };

    [Theory]
    [MemberData(nameof(Widths))]
    public void NoTextOfARow_IsCut(AppLocale locale, double width) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness(isInPlace: true);
        var open = h.OpenGroupAsync();
        Assert.True(open.IsCompleted);
        h.Put(A, new Shop("fails"), new Shop("stops"), new Shop("asks"), new Shop("closes", "pr") { Merged = true });
        h.Put(B, new Shop("decides", "integrate") { Questions = 2 });
        h.Put(C);
        h.Fail(h.Agent(A, "fails"));
        h.EndTurn(h.Agent(A, "stops"));
        h.AskPermission(h.Agent(A, "asks"));
        var localizer = new Localizer(locale);
        var waits = new WaitDesk(h.Hub, h.Sessions, h.Talks, h.Desk, h.Folders, localizer, h.Time, h.Checks, h.Reviews, new FakeLinkOpener(), h.Clipboard);
        var page = new OverviewViewModel(h.Hub, h.Open, new FakeGroupIssues(), h.Files, localizer, h.Time, new FakeLinkOpener(), h.Closer, h.Sessions, folders: h.Folders, desk: h.Desk, waits: waits);

        using var host = new ViewHost(new OverviewView { DataContext = page }, (int)width);

        Assert.True(host.Shows("OverviewRestart-app-fails"));
        Assert.True(host.Shows("OverviewDismiss-app-stops"));
        Assert.Empty(TextsOf(host["OverviewWorkspacesList"]).Where(IsCut).Select(t => t.Text));
    });

    private static bool IsCut(TextBlock text)
    {
        var whole = new TextBlock { FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight, FontStretch = text.FontStretch, Text = text.Text };
        whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return text.TextWrapping == TextWrapping.NoWrap && whole.DesiredSize.Width > text.ActualWidth + 0.5;
    }

    private static IEnumerable<TextBlock> TextsOf(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBlock { IsVisible: true, Text.Length: > 0 } text)
            {
                yield return text;
            }

            foreach (var below in TextsOf(child))
            {
                yield return below;
            }
        }
    }
}
