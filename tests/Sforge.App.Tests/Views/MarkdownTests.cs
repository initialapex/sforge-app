using System.Text;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Documents;
using System.Windows.Media;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views.Markdown;

namespace Sforge.App.Tests.Views;

/// <summary>
/// The markdown of req texts and inbox cards (markdown-subset, markdown-links): bold, italic, inline code, lists and
/// http/https links; anything else as its plain text.
/// </summary>
public sealed class MarkdownTests
{
    // Renders on the WPF thread with the app's resources, so theme references resolve as in the app.
    private static T Rendered<T>(string markdown, Func<IReadOnlyList<Block>, T> read, FakeLinkOpener? links = null) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        return read(new MarkdownRenderer(links ?? new FakeLinkOpener()).Render(markdown));
    });

    private static void Rendered(string markdown, Action<IReadOnlyList<Block>> check, FakeLinkOpener? links = null) =>
        Rendered(markdown, blocks =>
        {
            check(blocks);
            return true;
        }, links);

    [Fact]
    [Trait("AC", "markdown.subset")]
    public void Bold_IsABoldRun() => Rendered("**b**", blocks =>
    {
        Assert.Equal("b", TextOf(blocks));
        Assert.True(IsBold(RunOf(blocks, "b")));
    });

    [Theory]
    [Trait("AC", "markdown.subset")]
    [InlineData("*i*")]
    [InlineData("_i_")]
    public void Italic_IsAnItalicRun(string markdown) => Rendered(markdown, blocks =>
    {
        Assert.Equal("i", TextOf(blocks));
        Assert.True(IsItalic(RunOf(blocks, "i")));
    });

    [Fact]
    [Trait("AC", "markdown.subset")]
    public void InlineCode_IsInTheMonoFont_OnTheCodeBackground() => Rendered("`c`", blocks =>
    {
        var mono = (FontFamily)Application.Current.FindResource("App.Font.Mono");
        var code = ((SolidColorBrush)Application.Current.FindResource("App.Brush.Sunken")).Color;
        var run = RunOf(blocks, "c");

        Assert.Equal("c", TextOf(blocks));
        Assert.Contains(SelfAndAncestors(run), e => e.FontFamily.Source == mono.Source);
        Assert.Contains(SelfAndAncestors(run), e => e.Background is SolidColorBrush b && b.Color == code);
    });

    [Fact]
    [Trait("AC", "markdown.subset")]
    public void WebLink_IsAHyperlink() => Rendered("[t](https://x.y)", blocks =>
    {
        var link = Assert.Single(Inlines(blocks).OfType<Hyperlink>());
        Assert.Equal(new Uri("https://x.y"), link.NavigateUri);
        Assert.Equal("t", TextOf(link.Inlines));
    });

    [Fact]
    [Trait("AC", "markdown.subset")]
    public void RelativeLink_IsPlainText() => Rendered("[t](docs/a.md)", blocks =>
    {
        Assert.Empty(Inlines(blocks).OfType<Hyperlink>());
        Assert.Equal("t", TextOf(blocks));
    });

    [Theory]
    [Trait("AC", "markdown.subset")]
    [InlineData("- one\n- two **bold**\n- three")]
    [InlineData("* one\n* two **bold**\n* three")]
    [InlineData("1. one\n2. two **bold**\n3. three")]
    public void ListLines_AreAListWithOneItemPerLine_AndTheirInlineMarkdown(string markdown) => Rendered(markdown, blocks =>
    {
        var list = Assert.Single(blocks.OfType<List>());
        Assert.Equal(["one", "two bold", "three"], list.ListItems.Select(item => TextOf(item.Blocks)));
        Assert.True(IsBold(RunOf(list.ListItems.ElementAt(1).Blocks, "bold")));
    });

    [Theory]
    [Trait("AC", "markdown.subset")]
    [InlineData("| a | b |\n|---|---|\n| 1 | 2 |", new[] { "a", "b", "1", "2" })]
    [InlineData("```\nvar x = 1;\n```", new[] { "var x = 1;" })]
    [InlineData("# Title", new[] { "Title" })]
    public void TablesCodeBlocksAndHeadings_ShowAsTheirPlainText(string markdown, string[] words) => Rendered(markdown, blocks =>
    {
        var text = TextOf(blocks);
        Assert.All(words, word => Assert.Contains(word, text, StringComparison.Ordinal));
        Assert.Empty(AllBlocks(blocks).OfType<Table>());
        Assert.Empty(AllBlocks(blocks).OfType<List>());
        Assert.DoesNotContain(Inlines(blocks).OfType<Run>(), r => IsBold(r) || IsItalic(r));
        Assert.Empty(Inlines(blocks).OfType<Hyperlink>());
    });

    [Fact]
    [Trait("AC", "markdown.subset")]
    public void TextWithoutMarkdown_RendersAsTheSameText() => Rendered("Just a plain sentence, nothing more.", blocks =>
    {
        Assert.Equal("Just a plain sentence, nothing more.", TextOf(blocks));
        Assert.DoesNotContain(Inlines(blocks).OfType<Run>(), r => IsBold(r) || IsItalic(r));
    });

    [Fact]
    [Trait("AC", "markdown.link-opens")]
    public void ClickingAWebLink_OpensItThroughTheLinkOpener()
    {
        var links = new FakeLinkOpener();

        Rendered("[t](https://example.com)", blocks =>
        {
            var link = Assert.Single(Inlines(blocks).OfType<Hyperlink>());

            // A click as UI Automation (and a user) makes it.
            var invoke = (IInvokeProvider)new HyperlinkAutomationPeer(link).GetPattern(PatternInterface.Invoke);
            invoke.Invoke();
        }, links);

        // The address as the req wrote it; a Uri may add the root's slash.
        Assert.Equal("https://example.com", Assert.Single(links.Opened).TrimEnd('/'));
    }

    private static IEnumerable<Block> AllBlocks(IEnumerable<Block> blocks)
    {
        foreach (var block in blocks)
        {
            yield return block;
            var inner = block switch
            {
                List list => list.ListItems.SelectMany(item => item.Blocks),
                Section section => section.Blocks,
                _ => [],
            };
            foreach (var below in AllBlocks(inner))
            {
                yield return below;
            }
        }
    }

    private static IEnumerable<Inline> Inlines(IEnumerable<Block> blocks) =>
        AllBlocks(blocks).OfType<Paragraph>().SelectMany(p => Inlines(p.Inlines));

    private static IEnumerable<Inline> Inlines(IEnumerable<Inline> inlines)
    {
        foreach (var inline in inlines)
        {
            yield return inline;
            if (inline is Span span)
            {
                foreach (var below in Inlines(span.Inlines))
                {
                    yield return below;
                }
            }
        }
    }

    private static Run RunOf(IEnumerable<Block> blocks, string text) => Assert.Single(Inlines(blocks).OfType<Run>(), r => r.Text == text);

    private static IEnumerable<TextElement> SelfAndAncestors(TextElement element)
    {
        for (var e = element; e is not null; e = e.Parent as TextElement)
        {
            yield return e;
        }
    }

    private static bool IsBold(Run run) => SelfAndAncestors(run).Any(e => e.FontWeight == FontWeights.Bold);

    private static bool IsItalic(Run run) => SelfAndAncestors(run).Any(e => e.FontStyle == FontStyles.Italic);

    // The visible text: blocks and list items on their own lines, line breaks as "\n".
    private static string TextOf(IEnumerable<Block> blocks) => string.Join("\n", blocks.Select(TextOf));

    private static string TextOf(Block block) => block switch
    {
        Paragraph paragraph => TextOf(paragraph.Inlines),
        List list => string.Join("\n", list.ListItems.Select(item => TextOf(item.Blocks))),
        Section section => TextOf(section.Blocks),
        _ => new TextRange(block.ContentStart, block.ContentEnd).Text,
    };

    private static string TextOf(IEnumerable<Inline> inlines)
    {
        var text = new StringBuilder();
        foreach (var inline in inlines)
        {
            text.Append(inline switch
            {
                Run run => run.Text,
                LineBreak => "\n",
                Span span => TextOf(span.Inlines),
                _ => string.Empty,
            });
        }

        return text.ToString();
    }
}
