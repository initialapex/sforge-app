using System.Windows;
using System.Windows.Controls;
using MaterialDesignThemes.Wpf;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using Sforge.App.Views.Web;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;
using static Sforge.App.Tests.Views.DetailLayout;

namespace Sforge.App.Tests.Views;

/// <summary>The permission card, the failure strip and the mockup beside them in a narrow window.</summary>
public sealed class NarrowPermissionFailureTests
{
    // The height below the title bar of a window 850 high.
    private const double Height = 804;

    private static readonly string LongLine = "Error: " + string.Concat(Enumerable.Repeat("a very long last line that has to wrap or be cut in a narrow banner ", 4)).Trim();

    /// <summary>The composition control of WebView2 ends the app when it gets no height or no width.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(600, 0)]
    [InlineData(0, 400)]
    public void TheWebViewHost_NeverGivesItsBrowserNoSize(double width, double height) => AppResources.Run(() =>
    {
        var browser = new Border();
        var parent = new Grid { Children = { new MockupWebView { Content = browser } } };

        parent.Measure(new Size(width, height));
        parent.Arrange(new Rect(0, 0, width, height));
        parent.UpdateLayout();

        Assert.True(browser.ActualWidth >= 1 && browser.ActualHeight >= 1, $"The browser has {browser.RenderSize}.");
    });

    [Theory]
    [InlineData(Smallest, false, 110)]
    [InlineData(Smallest, true, 24)]
    [InlineData(Narrow, true, 110)]
    public void ALongLastLine_LeavesTheMockupRoom(double width, bool hasError, double least) => AppResources.Run(() =>
    {
        var s = new StopHarness();
        s.Stops.Write(Worktree, MockupStop(2));
        s.Workspace(Req());
        s.Hub.Apply(new AgentSessionEnded(S1, false, 3, "first\n" + LongLine, Now));
        var page = s.Page();
        page.SelectTabCommand.Execute(DetailTab.Sketch);
        if (hasError)
        {
            Assert.IsType<MockupViewModel>(page.Sketch.SelectedMockup).AcceptErrorText = new Localizer(AppLocale.TraditionalChinese).Format(
                "mockup.accept.error",
                @"claude could not be started: An error occurred trying to start process 'claude' with working directory 'C:\a\folder\with\a\long\name\.claude\worktrees\20261224-waiting'. The system cannot find the file specified",
                2, "接受 v2");
        }

        var view = Show(page, width, Height);

        var room = Bounds(Element(view, "MockupView"), view);
        // The narrowest page has room for the mockup or for a long reason; until the next press the reason matters more.
        Assert.True(room.Height >= least && room.Bottom <= Height + 0.5, $"The mockup has {room}.");
        Assert.Equal(LongLine, Assert.IsType<TextBox>(Element(view, "DetailFailureLastLine")).Text);
    });

    [Theory]
    [InlineData(PermissionRisk.Normal)]
    [InlineData(PermissionRisk.Risky)]
    public void AnEarlyPress_LeavesTheButtonsInTheirPlace(PermissionRisk risk) => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        h.Ask(PermissionCardHarness.Request("p", "Bash", new { command = "git push" }, risk));
        var page = h.Page();
        var view = Show(page, Narrow);
        var allow = Bounds(Element(view, "DetailPermissionAllow-p"), view);

        Assert.IsType<PermissionItemViewModel>(Assert.Single(page.AgentCards)).OnEarlyPress();
        view.UpdateLayout();

        Assert.True(Bounds(Element(view, "DetailPermissionHint-p"), view).Top >= allow.Bottom);
        Assert.Equal(allow, Bounds(Element(view, "DetailPermissionAllow-p"), view));
    });

    [Fact]
    public void TheFailureOutput_IsLeftAligned() => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        h.H.Hub.Apply(new AgentSessionEnded(PermissionCardHarness.S, false, 3, LongLine + "\n" + LongLine, Now));
        var page = h.Page();
        page.Failure!.ToggleCommand.Execute(null);
        var view = Show(page, Smallest);

        AssertLeftAligned(Element(view, "DetailFailureLastLine"));
        AssertLeftAligned(Element(view, "DetailFailureOutput"));
    });

    [Fact]
    public void TheContentOfACard_IsLeftAligned() => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        h.Ask(PermissionCardHarness.Request("p", "Bash", new { command = LongLine }, PermissionRisk.Normal));
        h.Ask(PermissionCardHarness.Request("w", "Write", new { file_path = "a.txt", content = LongLine }, PermissionRisk.Unchecked));
        h.Ask(PermissionCardHarness.Request("f", "mcp__mail__send", new { body = LongLine }, PermissionRisk.Unchecked));
        var view = Show(h.Page(), Smallest);

        AssertLeftAligned(Element(view, "DetailPermissionCommand-p"));
        AssertLeftAligned(Element(view, "DetailPermissionCommand-w"));
        AssertLeftAligned(Descendants(Element(view, "DetailPermissionFields-f")).OfType<TextBox>().Single());
    });

    [Theory]
    [InlineData("git status --short", "git status *", Smallest, false)]
    [InlineData("git status --short", "git status *", Narrow, true)]
    [InlineData("git status --short", "git status *", Default, true)]
    [InlineData(null, "mcp__claude_ai_Gmail__send_message", Smallest, false)]
    [InlineData(null, "mcp__claude_ai_Gmail__send_message", Default, true)]
    public void TheSessionRule_IsWhole_OrEndsWithAnEllipsis(string? command, string rule, double width, bool isWhole) => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        var asked = command is null
            ? PermissionCardHarness.Request("p", rule, new { to = "x" }, PermissionRisk.Unchecked)
            : PermissionCardHarness.Request("p", "Bash", new { command }, PermissionRisk.Normal);
        h.Ask(asked with { SessionRule = SessionRules.For(asked.ToolName, asked.Input, asked.Risk) });
        var view = Show(h.Page(), width);

        var button = Element(view, "DetailPermissionAllowSession-p");
        var text = Descendants(button).OfType<TextBlock>().Single(t => t.Text == rule);
        var (inner, outer) = (Bounds(text, view), Bounds(button, view));
        var card = Bounds(Element(view, "DetailPermission-p"), view);
        Assert.True(inner.Right <= outer.Right && outer.Right <= card.Right && outer.Left >= card.Left, $"rule {inner}, button {outer}, card {card}");

        var whole = new TextBlock { Text = rule, FontFamily = text.FontFamily, FontSize = text.FontSize };
        whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Assert.Equal((TextTrimming.CharacterEllipsis, isWhole), (text.TextTrimming, text.ActualWidth >= whole.DesiredSize.Width - 0.5));
        // The start can be read in the narrowest window.
        Assert.True(text.ActualWidth > 40, $"The rule has {text.ActualWidth}.");
    });

    [Fact]
    public void TheWarningSign_StaysOnTheLineOfItsTitle() => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        h.Ask(PermissionCardHarness.Request("p", "Bash", new { command = "git push -f" }, PermissionRisk.Risky, new GuardFinding("git-push-force", "Force push rewrites history.")));
        var view = Show(h.Page(), Smallest);

        var title = Bounds(Element(view, "DetailPermissionKind-p"), view);
        var icon = Bounds(Descendants(Element(view, "DetailPermission-p")).OfType<PackIcon>().First(i => i.Kind == PackIconKind.AlertOutline), view);
        Assert.True(icon.Right <= title.Left && icon.Top < title.Bottom && icon.Bottom > title.Top, $"icon {icon}, title {title}");
    });

    // Of the same font, every letter of a wrapped line takes the same width; a justified line stretches its spaces.
    private static void AssertLeftAligned(FrameworkElement element)
    {
        var box = Assert.IsType<TextBox>(element);
        Assert.True(box.LineCount > 1, "The text does not wrap.");
        var line = box.GetLineText(0).TrimEnd();
        var (space, start) = (line.IndexOf(' ', StringComparison.Ordinal), box.GetCharacterIndexFromLineIndex(0));
        var free = new TextBlock { Text = " ", FontFamily = box.FontFamily, FontSize = box.FontSize };
        free.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = box.GetRectFromCharacterIndex(start + space + 1).X - box.GetRectFromCharacterIndex(start + space).X;
        Assert.InRange(width, 0, free.DesiredSize.Width + 0.5);
    }
}
