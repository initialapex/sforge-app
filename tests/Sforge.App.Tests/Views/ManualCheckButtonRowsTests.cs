using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Views;

/// <summary>The buttons of a manual card that wrap: every line ends at the right edge, and lines never touch.</summary>
public sealed class ManualCheckButtonRowsTests
{
    /// <summary>What a card gets in the smallest window (800) beside the open chat panel.</summary>
    private const double CardWidth = 238;

    [Theory]
    [InlineData("rejudge", AppLocale.TraditionalChinese)]
    [InlineData("rejudge", AppLocale.English)]
    [InlineData("fail", AppLocale.TraditionalChinese)]
    [InlineData("fail", AppLocale.English)]
    [InlineData("error", AppLocale.TraditionalChinese)]
    [InlineData("error", AppLocale.English)]
    [InlineData("stale", AppLocale.TraditionalChinese)]
    [InlineData("stale", AppLocale.English)]
    public void TheLinesOfACard_EndAtTheRight_WithAGap(string state, AppLocale locale) => AppResources.Run(() =>
    {
        var h = new ChecksHarness("m1").Listed();
        var checks = ShownIn(h, locale);
        Bring(h, checks.Cards.Single(), state);

        var host = Host(checks.Cards.Single(), "ManualCheckCard");
        AssertLines(host);
        if (state == "rejudge")
        {
            var text = DetailLayout.Bounds(DetailLayout.Element(host, "CheckStatus-m1"), host);
            Assert.True(Lines(host)[0].Top - text.Bottom >= 7.5, "The first line touches its text.");
            Assert.True(Lines(host).Count > 1, "The case is about buttons that wrap.");
        }
    });

    internal static ManualChecksViewModel ShownIn(ChecksHarness h, AppLocale locale)
    {
        var desk = new ManualCheckDesk(
            h.H.Hub, h.H.Details, h.Recorder, h.Handoffs, h.Evidence, h.Conversations, new RecordingFileOpener(), h.H.Folders, h.Clipboard,
            new Localizer(locale), h.H.Time);
        var checks = desk.For(null, ChecksHarness.Id);
        checks.Enter();
        return checks;
    }

    internal static void Bring(ChecksHarness h, ManualCheckCardViewModel card, string state)
    {
        switch (state)
        {
            case "rejudge":
                card.PassCommand.Execute(null);
                h.WaitForTheUndo();
                card.RejudgeCommand.Execute(null);
                break;
            case "stale":
                h.Read(ChecksHarness.B);
                break;
            case "error":
                h.Recorder.Next = new CheckRecordResult(CheckRecordStatus.Failed, Message: "verify.json is busy");
                card.PassCommand.Execute(null);
                h.WaitForTheUndo();
                break;
            default:
                card.FailCommand.Execute(null);
                break;
        }
    }

    internal static Grid Host(object content, string template, double width = CardWidth)
    {
        ViewLoadTests.EnsureAppResources();
        var cards = new ResourceDictionary { Source = new Uri("pack://application:,,,/sforge-app;component/Views/ManualCheckCards.xaml") };
        var host = new Grid { Children = { new ContentControl { Content = content, ContentTemplate = (DataTemplate)cards[template], Focusable = false } } };
        TextElement.SetFontFamily(host, (FontFamily)Application.Current.FindResource("App.Font"));

        // Twice, as in a window: the steps stack once the card knows its width.
        for (var pass = 0; pass < 2; pass++)
        {
            host.Measure(new Size(width, 2000));
            host.Arrange(new Rect(0, 0, width, 2000));
            host.UpdateLayout();
        }

        return host;
    }

    internal static void AssertLines(Grid host)
    {
        var lines = Lines(host);
        Assert.NotEmpty(lines);
        Assert.All(lines, l => Assert.Equal(lines[0].Right, l.Right, 0.5));
        Assert.All(lines, l => Assert.True(l.Left >= 0 && l.Right <= host.ActualWidth, $"A line goes past the card: {l}"));
        Assert.All(lines.Zip(lines.Skip(1)), p => Assert.True(p.Second.Top - p.First.Bottom >= 7.5, $"Two lines touch: {p}"));
        Assert.All(Buttons(host), b => Assert.True(!IsCut(b), $"{b.Content} is cut."));
    }

    private static IEnumerable<Button> Buttons(Grid host) => DetailLayout.Descendants(host).OfType<Button>().Where(b => DetailLayout.IsShown(b));

    // The bounds of each line of buttons, from the top.
    private static List<Rect> Lines(Grid host) =>
        [.. Buttons(host).Select(b => DetailLayout.Bounds(b, host)).GroupBy(b => Math.Round(b.Top + (b.Height / 2))).OrderBy(g => g.Key).Select(g => g.Aggregate(Rect.Union))];

    private static bool IsCut(Button button) =>
        DetailLayout.Descendants(button).OfType<TextBlock>().Any(e => System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(e) is not null);
}
