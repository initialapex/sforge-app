using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Views;

/// <summary>The card of a manual case away from the detail page, in a container of 420 (reusable-card decision).</summary>
public sealed class ManualCheckCardViewTests
{
    [Fact]
    [Trait("AC", "manual-check.card-reuse")]
    public void TheCardAlone_StacksItsStepColumns_AndRecordsAVerdict() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var h = new ChecksHarness("m1").Listed();
        var card = h.Shown().Cards.Single();
        var cards = new ResourceDictionary { Source = new Uri("pack://application:,,,/Sforge.App;component/Views/ManualCheckCards.xaml") };
        var host = new Grid
        {
            Children = { new ContentControl { Content = card, ContentTemplate = (DataTemplate)cards["ManualCheckCard"] } },
        };
        System.Windows.Documents.TextElement.SetFontFamily(host, (FontFamily)Application.Current.FindResource("App.Font"));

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

    private static void Layout(FrameworkElement host, double width)
    {
        host.Measure(new Size(width, 2000));
        host.Arrange(new Rect(0, 0, width, 2000));
        host.UpdateLayout();
    }

    private static Rect TextWith(FrameworkElement host, string text)
    {
        var block = DetailLayout.Descendants(host).OfType<TextBlock>().FirstOrDefault(t => t.Text.Contains(text, StringComparison.Ordinal) && DetailLayout.IsShown(t))
            ?? throw new Xunit.Sdk.XunitException($"No text \"{text}\" is shown.");
        return DetailLayout.Bounds(block, host);
    }
}
