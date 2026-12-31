using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using Sforge.App.Views.Markdown;

namespace Sforge.App.Tests.Views;

/// <summary>The edges of a question's markdown: where tables start, what a fold shows, and links in odd places.</summary>
public sealed class MarkdownBlocksTests
{
    private const string Table = "| a | b |\n|---|---|\n| 1 | 2 |";

    [Theory]
    [InlineData("Intro:\n" + Table, "TextBlock,MarkdownTable")]
    [InlineData("Intro:\n\n" + Table + "\n\nEnd", "TextBlock,MarkdownTable,TextBlock")]
    [InlineData(Table + "\nEnd", "MarkdownTable,TextBlock")]
    [InlineData("```\nx\n" + Table + "\n```", "TextBlock")]
    [InlineData("a | b\nc | d", "TextBlock")]
    [InlineData("One | two\n---\nThree", "TextBlock,TextBlock")]
    public void ATableIsFound_AlsoRightBelowItsIntroduction(string markdown, string blocks) => AppResources.Run(() =>
        Assert.Equal(blocks, string.Join(',', Render(markdown).Select(b => b.GetType().Name))));

    [Fact]
    public void ACodeBlock_KeepsItsLines() => AppResources.Run(() =>
        Assert.Equal("x\n" + Table, MarkdownRenderer.PlainText(Assert.IsType<TextBlock>(Assert.Single(Render("```\nx\n" + Table + "\n```"))).Inlines)));

    [Theory]
    [InlineData("| a | b |\n|---|---|\n| `x\\|y` | 2 |", "a,b,x|y,2")]
    [InlineData("| a | b |\n|---|---|\n| x\\|y | `c|d` |", "a,b,x|y,c|d")]
    [InlineData("| a | b |\n|---|---|\n| 1 | 2 |\nEnd", "a,b,1,2,End")]
    [InlineData("a | b\n|---|\n1 | 2", "a,b,1,2")]
    [InlineData("| a | b |\n|---|---|\n| | 2 |", "a,b,,2")]
    public void ATable_ShowsItsCells_AndThePipesInThem(string markdown, string cells) => AppResources.Run(() =>
        Assert.Equal(cells, string.Join(',', Render(markdown).SelectMany(OneCardBench.Shown).OfType<TextBlock>().Select(t => MarkdownRenderer.PlainText(t.Inlines)))));

    [Fact]
    public void InlineCodeOutsideATable_KeepsItsBackslash() => AppResources.Run(() =>
        Assert.Equal(@"x\|y", MarkdownRenderer.PlainText(Assert.IsType<TextBlock>(Assert.Single(Render(@"`x\|y`"))).Inlines)));

    [Fact]
    public void ManyLongColumns_StayInTheirPlace() => AppResources.Run(() =>
    {
        var row = "|" + string.Concat(Enumerable.Repeat(" averyveryverylongword and more |", 7));
        var table = Assert.IsType<MarkdownTable>(Assert.Single(Render(row + "\n|" + string.Concat(Enumerable.Repeat("---|", 7)) + "\n" + row)));

        table.Measure(new Size(400, double.PositiveInfinity));
        Assert.InRange(table.DesiredSize.Width, 1, 400);
        table.Measure(new Size(5000, double.PositiveInfinity));
        Assert.InRange(table.DesiredSize.Width, 1000, 3000);
    });

    [Fact]
    public void AFoldedText_ShowsNoHalfLine_AndNoTabStop() => AppResources.Run(() =>
    {
        var blocks = new FoldedMarkdownBlocks
        {
            TextStyle = LineStyle(), Title = "T", FoldedHeight = 60, Text = "One.\n\nTwo.\\\nTwo b.\n\n[link](https://a.b/)",
        };
        Layout(blocks);
        Assert.Equal((60, true), (blocks.ActualHeight, blocks.IsCut));
        Assert.Equal(50, VisualTreeHelper.GetClip(blocks)!.Bounds.Height);
        Assert.Equal(KeyboardNavigationMode.None, KeyboardNavigation.GetTabNavigation(blocks));

        blocks.IsExpanded = true;
        Layout(blocks);
        Assert.True(blocks.ActualHeight > 90 && blocks.IsCut);
        Assert.Equal(KeyboardNavigationMode.Continue, KeyboardNavigation.GetTabNavigation(blocks));
        Assert.Equal("T  One.\nTwo.\nTwo b.\nlink", AutomationProperties.GetName(blocks));
        Assert.NotNull(UIElementAutomationPeer.CreatePeerForElement(blocks));
    });

    [Theory]
    [InlineData("PR {0} 合併了嗎？", "PR {0} 合併了嗎？")]
    [InlineData("**PR {0} 合併了嗎？**", "PR {0} 合併了嗎？")]
    [InlineData("PR `{0}` 合併了嗎？", "PR {0} 合併了嗎？")]
    [InlineData("PR <{0}> 合併了嗎？", "PR {0} 合併了嗎？")]
    [InlineData("[PR #7]({0}) 合併了嗎？", "PR #7 合併了嗎？")]
    public void ThePrAddress_IsTheLink_HoweverItIsWritten(string question, string shown) => AppResources.Run(() =>
    {
        const string Url = "https://github.com/o/r/pull/7";
        ViewLoadTests.EnsureAppResources();
        using var bench = new DecisionBench();
        bench.Ask("q", new AskedQuestion("PR", string.Format(null, question, Url), new("已合併"), new("要再改")));
        var link = Assert.IsType<QuestionLink>(bench.Card.Cards[0].Link);
        var block = new TextBlock();
        DecisionText.SetIsMarkdown(block, true);
        DecisionText.SetLink(block, link);
        DecisionText.SetText(block, bench.Card.Cards[0].Content.Question);

        Assert.Equal(string.Format(null, shown, Url), MarkdownRenderer.PlainText(block.Inlines));
        var address = Assert.Single(Links(block.Inlines));
        Assert.Equal("DetailLink-q", AutomationProperties.GetAutomationId(address));
        ((IInvokeProvider)ContentElementAutomationPeer.CreatePeerForElement(address).GetPattern(PatternInterface.Invoke)).Invoke();
        Assert.Equal([Url], bench.Links.Opened);
    });

    [Theory]
    [InlineData("選**這個**、改 __init__.py", "改 __init__.py ", "選這個、改 __init__.py")]
    [InlineData("選**這個**", "not picked any more", "選這個")]
    [InlineData("選**這個**", null, "選這個")]
    public void WhatTheDeveloperTyped_StaysAsTyped(string answer, string? typed, string shown) => AppResources.Run(() =>
        Assert.Equal(shown, MarkdownAnswerConverter.Instance.Convert([answer, typed!], typeof(string), null, null!)));

    [Fact]
    public void TheAnswerSentBefore_IsQuotedInWords_AndWhatWasTypedAsTyped() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var bench = new DecisionBench();
        bench.Ask("q", new AskedQuestion("A", "A?", new("**X**"), new("Y")) { MultiSelect = true }, new AskedQuestion("B", "B?", new("`Z`"), new("Y")));
        bench.Ask("next", DecisionBench.Scope);
        bench.Desk.Pick("q", 0, new QuestionPick([0], "__init__.py"));
        bench.Desk.Pick("q", 1, new QuestionPick([0]));
        bench.Desk.Send("q");
        using var view = new ViewHost(new WorkspaceDetailView { DataContext = bench.Page }, 900);

        Assert.Equal("✓ 上一題已送出：A → X, __init__.py、B → Z", ((TextBlock)view["DetailQuestionAnswered-q"]).Text);
    });

    // chat/markdown.js must show the same: it has no tests of its own, so compare it by hand when these change.
    [Theory]
    [InlineData("**重點：**說明", "<b>重點：</b>說明")]
    [InlineData("前文**（注意）**後文", "前文<b>（注意）</b>後文")]
    [InlineData("這是**「引用」**的字", "這是<b>「引用」</b>的字")]
    [InlineData("看**`a.cs`**這個檔", "看<b><c>a.cs</c></b>這個檔")]
    [InlineData("用**“引號”**的字", "用<b>“引號”</b>的字")]
    [InlineData("版本**(v2)**已發佈", "版本<b>(v2)</b>已發佈")]
    [InlineData("說明*（斜體）*後文", "說明<i>（斜體）</i>後文")]
    [InlineData("這是***「重點」***的字", "這是<i><b>「重點」</b></i>的字")]
    [InlineData("**一：**甲、**二：**乙", "<b>一：</b>甲、<b>二：</b>乙")]
    [InlineData("**注意！***很*重要", "<b>注意！</b><i>很</i>重要")]
    [InlineData("한국어**(강조)**입니다", "한국어<b>(강조)</b>입니다")]
    [InlineData("**Note:** text", "<b>Note:</b> text")]
    [InlineData("**Note:**text", "**Note:**text")]
    [InlineData("中文**粗體**中文", "中文<b>粗體</b>中文")]
    [InlineData("** 重點：** 說明", "** 重點：** 說明")]
    [InlineData("a**b", "a**b")]
    [InlineData("2 ** 3 ** 4", "2 ** 3 ** 4")]
    [InlineData("3*4*5", "3<i>4</i>5")]
    [InlineData("檔名 src/**/*.cs 都算", "檔名 src/**/*.cs 都算")]
    [InlineData("檔名src/**/*.cs都算", "檔名src/**/*.cs都算")]
    [InlineData("寫成 `**重點：**說明` 才對", "寫成 <c>**重點：**說明</c> 才對")]
    [InlineData("\\*\\*重點：\\*\\*說明", "**重點：**說明")]
    [InlineData("改 __init__.py", "改 <b>init</b>.py")]
    [InlineData("改__「引用」__的字", "改__「引用」__的字")]
    public void EmphasisBesideChinese_IsAsInTheConversation(string markdown, string shown) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        Assert.Equal(shown, Marked(new MarkdownRenderer(new FakeLinkOpener()).RenderInlines(markdown)));
    });

    private static string Marked(IEnumerable<Inline> inlines) => string.Concat(inlines.Select(i => i switch
    {
        Bold bold => $"<b>{Marked(bold.Inlines)}</b>",
        Italic italic => $"<i>{Marked(italic.Inlines)}</i>",
        Run run => run.ReadLocalValue(TextElement.BackgroundProperty) == DependencyProperty.UnsetValue ? run.Text : $"<c>{run.Text}</c>",
        _ => throw new InvalidOperationException(i.GetType().Name),
    }));

    private static IReadOnlyList<FrameworkElement> Render(string markdown) => new MarkdownRenderer(new FakeLinkOpener()).RenderBlocks(markdown);

    private static IEnumerable<Hyperlink> Links(IEnumerable<Inline> inlines) =>
        inlines.SelectMany(i => i is Hyperlink link ? [link] : i is Span span ? Links(span.Inlines) : []);

    private static Style LineStyle()
    {
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(TextBlock.LineHeightProperty, 20.0));
        style.Setters.Add(new Setter(TextBlock.LineStackingStrategyProperty, LineStackingStrategy.BlockLineHeight));
        return style;
    }

    private static void Layout(FrameworkElement element)
    {
        element.Measure(new Size(400, double.PositiveInfinity));
        element.Arrange(new Rect(element.DesiredSize));
        element.UpdateLayout();
    }
}
