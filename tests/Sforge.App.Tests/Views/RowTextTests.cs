using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>
/// No text of a row of the lists is cut by the buttons beside it (answer-in-place.look). The command of a permission and the
/// names of the questions may be of any length: they end in an ellipsis, with the whole text in the tooltip.
/// </summary>
public sealed class RowTextTests
{
    // The width that 總覽 has beside its scroll bar in a window of 1280, 985 and 800.
    public static TheoryData<AppLocale, double> OverviewWidths => new()
    {
        { AppLocale.TraditionalChinese, 1168 }, { AppLocale.TraditionalChinese, 873 }, { AppLocale.TraditionalChinese, 688 },
        { AppLocale.English, 1168 }, { AppLocale.English, 873 }, { AppLocale.English, 688 },
    };

    // That of 工作區, beside the closed chat panel too.
    public static TheoryData<AppLocale, double> WorkspacesWidths => new()
    {
        { AppLocale.TraditionalChinese, 1121 }, { AppLocale.TraditionalChinese, 826 }, { AppLocale.TraditionalChinese, 641 },
        { AppLocale.English, 1121 }, { AppLocale.English, 826 }, { AppLocale.English, 641 },
    };

    [Theory]
    [MemberData(nameof(OverviewWidths))]
    public void NoTextOfARowOfTheOverview_IsCut(AppLocale locale, double width) => Run(locale, (h, localizer, waits) =>
    {
        var page = new OverviewViewModel(h.Hub, h.Open, new FakeGroupIssues(), h.Files, localizer, h.Time, new FakeLinkOpener(), h.Closer, h.Sessions, folders: h.Folders, desk: h.Desk, waits: waits);

        using var host = new ViewHost(new OverviewView { DataContext = page }, (int)width);

        Assert.True(host.Shows("OverviewRestart-app-fails"));
        Assert.True(host.Shows("OverviewDismiss-app-stops"));
        Assert.Empty(TextsOf(host["OverviewWorkspacesList"]).Where(IsCut).Select(t => $"{t.Text} has {t.ActualWidth:0}"));
    });

    [Theory]
    [MemberData(nameof(WorkspacesWidths))]
    public void NoTextOfARowOfTheWorkspaces_IsCut(AppLocale locale, double width) => Run(locale, (h, localizer, waits) =>
    {
        var page = PageOf(h, localizer, waits);

        using var host = new ViewHost(new WorkspacesView { DataContext = page }, (int)width);

        Assert.True(host.Shows("WorkspaceRestart-app-fails"));
        Assert.True(host.Shows("WorkspaceOpen-tools-decides"));
        Assert.Empty(TextsOf((FrameworkElement)((WorkspacesView)host.View).FindName("LiveList")).Where(IsCut).Select(t => $"{t.Text} has {t.ActualWidth:0}"));
    });

    [Theory]
    [InlineData(AppLocale.TraditionalChinese)]
    [InlineData(AppLocale.English)]
    public void TheButtonsOfAWorkspace_GoBelowItsTextOnlyInTheNarrowestWindow(AppLocale locale) => Run(locale, (h, localizer, waits) =>
    {
        var page = PageOf(h, localizer, waits);
        using var host = new ViewHost(new WorkspacesView { DataContext = page }, 1121);
        var height = HeightAt(1121);

        Assert.Equal(height, HeightAt(826), 1.0);
        Assert.InRange(HeightAt(641), height + 30, height + 45);

        double HeightAt(double width)
        {
            host.View.Width = width;
            ViewHost.Drain();
            return host["WorkspaceToggle-app-asks"].ActualHeight;
        }
    });

    [Theory]
    [InlineData(1121)]
    [InlineData(826)]
    [InlineData(641)]
    public void WhatElseWaits_LeavesTheReasonItsLine(double width) => Run(AppLocale.English, (h, localizer, waits) =>
    {
        using var host = new ViewHost(new WorkspacesView { DataContext = PageOf(h, localizer, waits) }, (int)width);

        var (reason, other) = (host["WorkspaceReason-tools-several"], host["WorkspaceOther-tools-several"]);
        Assert.True(other.TranslatePoint(default, reason).Y >= reason.ActualHeight);
    });

    private static WorkspacesViewModel PageOf(OneListHarness h, Localizer localizer, WaitDesk waits) => new WorkspacesViewModel(
        h.Hub, new FakeWorkspaceSource(), localizer, h.Time, h.Detail, h.Panel, h.Archives, new FakeLinkOpener(), h.Agents, h.Sessions,
        new FakeClaudeAvailability(isAvailable: true), h.Open, h.Closer, files: h.Files, folders: h.Folders, desk: h.Desk, waits: waits);

    private static void Run(AppLocale locale, Action<OneListHarness, Localizer, WaitDesk> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness(isInPlace: true);
        var open = h.OpenGroupAsync();
        Assert.True(open.IsCompleted);
        h.Put(A, new Shop("fails"), new Shop("stops"), new Shop("asks"), new Shop("closes", "pr") { Merged = true });
        h.Put(B, new Shop("decides", "integrate") { Questions = 2 }, new Shop("checks", "verify") { ManualCases = 1 }, new Shop("asks-two"), new Shop("several", "verify") { Questions = 1, ManualCases = 1 });
        h.Put(C);
        h.Fail(h.Agent(A, "fails"));
        h.EndTurn(h.Agent(A, "stops"));
        h.AskPermission(h.Agent(A, "asks"));
        h.Hub.Apply(new PermissionRequested(DecisionBench.AskOf("two", DecisionBench.Scope, DecisionBench.Notice) with { SessionId = h.Agent(B, "asks-two") }, Now));
        var several = h.Agent(B, "several");
        h.AskPermission(several);
        h.Hub.Apply(new PermissionRequested(InboxHub.Ask(several, "p-more", "dotnet build", PermissionRisk.Normal), Now));
        var localizer = new Localizer(locale);
        test(h, localizer, new WaitDesk(h.Hub, h.Sessions, h.Talks, h.Desk, h.Folders, localizer, h.Time, h.Checks, h.Reviews, new FakeLinkOpener(), h.Clipboard));
    });

    private static bool IsCut(TextBlock text)
    {
        var words = text.ToolTip as string == text.Text && text.Text.IndexOfAny([':', '：']) is >= 0 and var end ? text.Text[..(end + 1)] : text.Text;
        var whole = new TextBlock { FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight, FontStretch = text.FontStretch, Text = words };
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
