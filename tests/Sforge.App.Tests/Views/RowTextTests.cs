using System.Windows;
using System.Windows.Automation;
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
    public static TheoryData<AppLocale, double> ListWidths => new()
    {
        { AppLocale.TraditionalChinese, 300 }, { AppLocale.TraditionalChinese, 248 }, { AppLocale.English, 300 }, { AppLocale.English, 248 },
    };

    // A title and a reason end in an ellipsis; nothing else of a row may, and the tooltip has all of it.
    [Theory]
    [MemberData(nameof(ListWidths))]
    public void OnlyTheTitleAndTheReasonOfARow_AreCut_AndTheTooltipHasThem(AppLocale locale, double width) => Run(locale, (h, localizer, waits) =>
    {
        var page = PageOf(h, localizer, waits);

        using var host = new ViewHost(new WorkspacesView { DataContext = page });
        host["WorkspacesListPane"].Width = width;
        ViewHost.Drain();

        Assert.True(host.Shows("WorkspaceOpen-tools-decides"));
        var cut = TextsOf(host["WorkspacesListBox"]).Where(IsCut).ToList();
        Assert.Empty(cut.Where(t => t.TextTrimming != TextTrimming.CharacterEllipsis || !IsTitleOrReason(t)).Select(t => $"{t.Text} has {t.ActualWidth:0}"));
        foreach (var row in page.Rows())
        {
            Assert.All(new[] { row.Title, row.ReasonText, row.OtherText }.OfType<string>(), text => Assert.Contains(text, row.ToolTipText, StringComparison.Ordinal));
        }
    });

    [Theory]
    [MemberData(nameof(ListWidths))]
    public void EveryRowOfOneKind_HasTheSameHeight_AtEveryWidth(AppLocale locale, double width) => Run(locale, (h, localizer, waits) =>
    {
        using var host = new ViewHost(new WorkspacesView { DataContext = PageOf(h, localizer, waits) });
        host["WorkspacesListPane"].Width = width;
        ViewHost.Drain();

        var height = host["WorkspaceRow-app-asks"].ActualHeight;
        Assert.InRange(height, 60, 80);
        Assert.All(["WorkspaceRow-tools-several", "WorkspaceRow-tools-decides", "WorkspaceRow-app-fails"], id => Assert.Equal(height, host[id].ActualHeight, 1.0));
    });

    private static bool IsTitleOrReason(TextBlock text) =>
        AutomationProperties.GetAutomationId(text) is { } id && (id.StartsWith("WorkspaceTitle-", StringComparison.Ordinal) || id.StartsWith("WorkspaceReason-", StringComparison.Ordinal));

    private static WorkspacesViewModel PageOf(OneListHarness h, Localizer localizer, WaitDesk waits) => new WorkspacesViewModel(
        h.Hub, new FakeWorkspaceSource(), localizer, h.Time, h.Detail, h.Panel, h.Archives, h.Agents,
        new FakeClaudeAvailability(isAvailable: true), h.Open, files: h.Files, desk: h.Desk, waits: waits);

    private static void Run(AppLocale locale, Action<OneListHarness, Localizer, WaitDesk> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness(hasPages: true);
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
        test(h, localizer, new WaitDesk(h.Hub, h.Sessions, h.Talks, h.Desk, h.Folders, localizer, h.Time, h.Checks, new FakeLinkOpener(), h.Clipboard));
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
