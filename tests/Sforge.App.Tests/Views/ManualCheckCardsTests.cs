using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Views;

/// <summary>The layout of the manual cards, without a page.</summary>
public sealed class ManualCheckCardsTests
{
    private const string Cards = "pack://application:,,,/sforge-app;component/Views/ManualCheckCards.xaml";

    [Fact]
    public void TheCardAlone_StacksItsStepColumns_AndRecordsAVerdict() => AppResources.Run(() =>
    {
        var h = new ChecksHarness("m1").Listed();
        var host = Host(h.Shown().Cards.Single(), "ManualCheckCard");

        Layout(host, 420);
        var (doing, seeing) = (TextWith(host, "Press save"), TextWith(host, "A check mark shows"));
        Assert.True(seeing.Top >= doing.Bottom - 0.5, "Narrow: what to see stands below what to do.");
        Assert.True(seeing.Right <= 420.5 && doing.Right <= 420.5, "Narrow: nothing goes past the container.");

        Layout(host, 900);
        (doing, seeing) = (TextWith(host, "Press save"), TextWith(host, "A check mark shows"));
        Assert.True(seeing.Left >= doing.Right - 0.5, "Wide: the two columns stand side by side.");

        var pass = (ButtonBase)DetailLayout.Element(host, "CheckPass-m1");
        pass.Command.Execute(pass.CommandParameter);
        h.WaitForTheUndo();
        Assert.Equal("m1", Assert.Single(h.Recorder.Calls).CaseId);
    });

    [Theory]
    [InlineData("rejudge")]
    [InlineData("stale")]
    [InlineData("error")]
    [InlineData("fail")]
    public void EveryButtonOfANarrowCard_IsWhole(string state) => AppResources.Run(() =>
    {
        var h = new ChecksHarness("m1").Listed();
        var card = h.Shown().Cards.Single();
        Bring(h, card, state);
        var host = Host(card, "ManualCheckCard");
        Layout(host, 380);

        var buttons = DetailLayout.Descendants(host).OfType<Button>().Where(DetailLayout.IsShown).ToList();
        Assert.NotEmpty(buttons);
        Assert.All(buttons, b =>
        {
            var at = DetailLayout.Bounds(b, host);
            Assert.True(at.Left >= 0 && at.Right <= 380.5, $"{b.Content} goes past the card: {at}");
            Assert.True(at.Width >= b.DesiredSize.Width - b.Margin.Left - 0.5, $"{b.Content} is cut.");
        });
    });

    private static void Bring(ChecksHarness h, ManualCheckCardViewModel card, string state)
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
                h.Recorder.Next = new Core.Checks.CheckRecordResult(Core.Checks.CheckRecordStatus.Failed, Message: "verify.json is busy");
                card.PassCommand.Execute(null);
                h.WaitForTheUndo();
                break;
            default:
                card.FailCommand.Execute(null);
                break;
        }
    }

    private static Grid Host(object content, string template)
    {
        ViewLoadTests.EnsureAppResources();
        var cards = new ResourceDictionary { Source = new Uri(Cards) };
        var host = new Grid { Children = { new ContentControl { Content = content, ContentTemplate = (DataTemplate)cards[template], Focusable = false } } };
        TextElement.SetFontFamily(host, (FontFamily)Application.Current.FindResource("App.Font"));
        return host;
    }

    private static void Layout(FrameworkElement host, double width)
    {
        host.Measure(new Size(width, 2000));
        host.Arrange(new Rect(0, 0, width, 2000));
        host.UpdateLayout();
    }

    private static Rect TextWith(FrameworkElement host, string text) => DetailLayout.Bounds(
        DetailLayout.Descendants(host).OfType<TextBlock>().First(t => t.Text.Contains(text, StringComparison.Ordinal) && DetailLayout.IsShown(t)), host);
}
