using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using Sforge.App.Views.Markdown;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Views;

/// <summary>Tables, headings and code in what a stopped agent said last, in the real view.</summary>
public sealed class StoppedCardTableTests
{
    private const string Table = "| Part | Days |\n|------|------|\n| Decoder | 2 |\n| CLI `hex\\|bin` | 1 |";
    private const string Report = "## Result\n\nIt **cannot** yet.\n\n```\nsforge list\n```\n\nEstimate:\n" + Table;

    private readonly StopHarness _s = new();

    [Fact]
    [Trait("AC", "stopped-card.expanded-blocks")]
    public void Expanded_TablesHeadingsAndCode_ShowAsSuch() => AppResources.Run(() =>
    {
        var (page, view) = Stopped(Report);
        Toggle(page, view);
        var card = DetailLayout.Element(view, "DetailPausedText");

        var table = Assert.Single(Shown(card).OfType<MarkdownTable>());
        var cells = Texts(table).ToList();
        Assert.Equal(["Part", "Days", "Decoder", "2", "CLI hex|bin", "1"], cells.Select(WordsOf));
        Assert.All(cells.Take(2), c => Assert.Equal(FontWeights.Bold, c.FontWeight));
        Assert.Equal(FontWeights.Bold, Block(card, "Result").FontWeight);
        Assert.Same(Application.Current.FindResource("App.Brush.Sunken"), Block(card, "sforge list").Background);
        Assert.DoesNotContain("---", OneCardBench.TextOf(card), StringComparison.Ordinal);
        Assert.DoesNotContain("| ", OneCardBench.TextOf(card), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "stopped-card.expanded-blocks")]
    public void Expanded_ALongTable_ScrollsInAtMost240_AndFoldsAgain() => AppResources.Run(() =>
    {
        var (page, view) = Stopped("Rows:\n\n| Row | Value |\n|---|---|\n" + string.Join('\n', Enumerable.Range(1, 40).Select(i => $"| Row {i} | {i} |")));
        var folded = FoldedText(view);
        Toggle(page, view);

        Assert.Single(Shown(DetailLayout.Element(view, "DetailPausedText")).OfType<MarkdownTable>());
        var scroller = Assert.Single(DetailLayout.Descendants(view).OfType<ScrollViewer>(), s => DetailLayout.IsShown(s) && s.MaxHeight == 240);
        Assert.Equal(240, scroller.ActualHeight);
        Assert.True(scroller.ScrollableHeight > 0);

        Toggle(page, view);
        Assert.Equal(folded, FoldedText(view));
        Assert.Equal("… Row 38 · 38\nRow 39 · 39\nRow 40 · 40", folded);
    });

    [Fact]
    [Trait("AC", "stopped-card.folded-table")]
    public void Folded_ATableAtTheEnd_ShowsItsRowsAsPlainText() => AppResources.Run(() =>
        Assert.Equal("… Part · Days\nDecoder · 2\nCLI hex|bin · 1", FoldedText(Stopped(Report).View)));

    [Fact]
    [Trait("AC", "stopped-card.folded-table")]
    public void Folded_TheRuleOfATable_IsNoLineThatIsLeftOut() => AppResources.Run(() =>
    {
        var view = Stopped(Table).View;
        Assert.Equal("Part · Days\nDecoder · 2\nCLI hex|bin · 1", FoldedText(view));
        Assert.Null(DetailLayout.Find(view, "DetailPausedToggle"));
    });

    [Fact]
    [Trait("AC", "stopped-card.folded-table")]
    public void Folded_PipesThatAreNoTable_Stay() => AppResources.Run(() =>
    {
        var prose = FoldedText(Stopped(Table + "\n\nRun `a | b` now.").View);
        Assert.Equal("… Decoder · 2\nCLI hex|bin · 1\nRun a | b now.", prose);

        // The code ends in the rule of a table; the real table is below it.
        var code = FoldedText(new StoppedCardTableTests().Stopped("```\n| a | b |\n|---|---|\n```\n| x | y |\n|---|---|").View);
        Assert.Contains("|---|---|", code, StringComparison.Ordinal);
        Assert.EndsWith("x · y", code, StringComparison.Ordinal);
    });

    private (WorkspaceDetailViewModel Page, WorkspaceDetailView View) Stopped(string text)
    {
        _s.Workspace(Req());
        _s.Hub.Apply(new MessageSent(StopHarness.S1, "go", _s.Time.GetUtcNow()));
        _s.Hub.Apply(new ChatEventReceived(new AssistantText(StopHarness.S1, text), _s.Time.GetUtcNow()));
        _s.Hub.Apply(new ChatEventReceived(new TurnCompleted(StopHarness.S1, "success", false, text, 0.1m, 0.1m), _s.Time.GetUtcNow()));
        var page = DetailLayout.Create(_s, AppLocale.TraditionalChinese);
        page.Open(StopHarness.Id);
        return (page, DetailLayout.Show(page, DetailLayout.Default));
    }

    private static void Toggle(WorkspaceDetailViewModel page, WorkspaceDetailView view)
    {
        page.Paused!.ToggleCommand.Execute(null);
        DetailLayout.Place(view, DetailLayout.Default, page.Paused.IsExpanded ? 1401 : 1400);
    }

    private static string FoldedText(WorkspaceDetailView view) =>
        OneCardBench.TextOf(DetailLayout.Element(view, "DetailPausedText")).ReplaceLineEndings("\n");

    private static TextBlock Block(DependencyObject card, string words) => Assert.Single(Texts(card), t => WordsOf(t) == words);

    private static string WordsOf(TextBlock block) => MarkdownRenderer.PlainText(block.Inlines);

    private static IEnumerable<TextBlock> Texts(DependencyObject root) => Shown(root).OfType<TextBlock>();

    private static IEnumerable<DependencyObject> Shown(DependencyObject root) => OneCardBench.Shown(root);
}
