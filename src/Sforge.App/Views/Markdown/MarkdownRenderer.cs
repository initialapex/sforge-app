using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Sforge.App.Services;
using MdBlock = Markdig.Syntax.Block;
using MdInline = Markdig.Syntax.Inlines.Inline;
using MdTable = Markdig.Extensions.Tables.Table;
using MdTableRow = Markdig.Extensions.Tables.TableRow;
using WpfBlock = System.Windows.Documents.Block;
using WpfInline = System.Windows.Documents.Inline;

namespace Sforge.App.Views.Markdown;

/// <summary>
/// Turns the markdown of req texts and decision cards into WPF blocks (markdown-sections, markdown-subset): bold,
/// italic, inline code in the mono font on the code background, lists, and http/https links that open through
/// <see cref="ILinkOpener"/> (markdown-links); anything else shows as its plain text.
/// </summary>
public sealed partial class MarkdownRenderer
{
    // CommonMark, and bold also between punctuation and a Chinese character, as chat/markdown.js does: pipe tables stay paragraphs of text (markdown-subset).
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseCjkFriendlyEmphasis().Build();

    // Only for RenderBlocks, which has a place for a table.
    private static readonly MarkdownPipeline TablePipeline = new MarkdownPipelineBuilder().UseCjkFriendlyEmphasis().UsePipeTables().Build();

    // The space between two blocks of RenderBlocks.
    private const double BlockGap = 10;

    private readonly ILinkOpener _links;

    public MarkdownRenderer(ILinkOpener links)
    {
        ArgumentNullException.ThrowIfNull(links);
        _links = links;
    }

    /// <summary>The blocks of <paramref name="markdown"/>; none for null or empty text.</summary>
    public IReadOnlyList<WpfBlock> Render(string? markdown)
    {
        if (string.IsNullOrEmpty(markdown))
        {
            return [];
        }

        var blocks = new List<WpfBlock>();
        foreach (var block in Markdig.Markdown.Parse(markdown, Pipeline))
        {
            if (ToBlock(block) is { } wpf)
            {
                blocks.Add(wpf);
            }
        }

        return blocks;
    }

    /// <summary>
    /// The inlines of <paramref name="markdown"/> for one TextBlock: blocks on their own lines (a blank line between
    /// paragraphs), list items as "• " or "1. " lines; none for null or empty text.
    /// </summary>
    public IReadOnlyList<WpfInline> RenderInlines(string? markdown)
    {
        var inlines = new List<WpfInline>();
        if (string.IsNullOrEmpty(markdown))
        {
            return inlines;
        }

        MdBlock? previous = null;
        foreach (var block in Markdig.Markdown.Parse(markdown, Pipeline))
        {
            var start = inlines.Count;
            AddFlat(block, inlines, string.Empty);
            if (inlines.Count == start)
            {
                continue;
            }

            if (previous is not null)
            {
                // A blank line between blocks; a list that follows a paragraph starts on the next line.
                var breaks = block is ListBlock && previous is not ListBlock ? 1 : 2;
                for (var k = 0; k < breaks; k++)
                {
                    inlines.Insert(start, new LineBreak());
                }
            }

            previous = block;
        }

        return inlines;
    }

    /// <summary>
    /// The blocks of <paramref name="markdown"/> to show below each other: a <see cref="MarkdownTable"/> for each pipe table,
    /// else a TextBlock; none for null or empty text.
    /// </summary>
    public IReadOnlyList<FrameworkElement> RenderBlocks(string? markdown)
    {
        var blocks = new List<FrameworkElement>();
        if (string.IsNullOrEmpty(markdown))
        {
            return blocks;
        }

        MdBlock? previous = null;
        foreach (var block in Markdig.Markdown.Parse(ApartFromTables(markdown), TablePipeline))
        {
            if (ToElement(block) is not { } element)
            {
                continue;
            }

            // As in RenderInlines, a list that follows a paragraph starts on the next line.
            var isClose = previous is null || (block is ListBlock && previous is not ListBlock);
            element.Margin = new Thickness(0, isClose ? 0 : BlockGap, 0, 0);
            blocks.Add(element);
            previous = block;
        }

        return blocks;
    }

    private FrameworkElement? ToElement(MdBlock block)
    {
        if (block is MdTable table)
        {
            var columns = table.OfType<MdTableRow>().Max(r => r.Count);
            return new MarkdownTable(
                table.OfType<MdTableRow>().SelectMany(row => Enumerable.Range(0, columns).Select(c => Cell(table, row, c))), columns);
        }

        var inlines = new List<WpfInline>();
        AddFlat(block, inlines, string.Empty);
        if (inlines.Count == 0)
        {
            return null;
        }

        var text = new TextBlock();
        text.Inlines.AddRange(inlines);
        if (block is HeadingBlock)
        {
            text.FontWeight = FontWeights.Bold;
        }
        else if (block is CodeBlock)
        {
            text.SetResourceReference(TextBlock.FontFamilyProperty, "App.Font.Mono");
            text.SetResourceReference(TextBlock.BackgroundProperty, "App.Brush.Sunken");
        }

        return text;
    }

    private TextBlock Cell(MdTable table, MdTableRow row, int column)
    {
        var inlines = new List<WpfInline>();
        if (column < row.Count)
        {
            AddFlat(row[column], inlines, string.Empty);
        }

        var alignment = column < table.ColumnDefinitions.Count ? table.ColumnDefinitions[column].Alignment : null;
        var cell = new TextBlock
        {
            TextAlignment = alignment switch
            {
                TableColumnAlign.Center => TextAlignment.Center,
                TableColumnAlign.Right => TextAlignment.Right,
                _ => TextAlignment.Left,
            },
        };
        cell.Inlines.AddRange(inlines);
        return cell;
    }

    // Markdig takes a table only after a blank line, but agents write one right below its introduction, and the page of the
    // conversation shows that as a table too.
    private static string ApartFromTables(string markdown)
    {
        var lines = markdown.ReplaceLineEndings("\n").Split('\n').ToList();
        var isCode = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (CodeFence().IsMatch(lines[i]))
            {
                isCode = !isCode;
            }
            else if (!isCode && i > 1 && lines[i].Contains('|', StringComparison.Ordinal) && TableRule().IsMatch(lines[i])
                && lines[i - 1].Contains('|', StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(lines[i - 2]))
            {
                lines.Insert(i - 1, string.Empty);
                i++;
            }
        }

        return string.Join('\n', lines);
    }

    [GeneratedRegex(@"^\s*(```|~~~)")]
    private static partial Regex CodeFence();

    // The line below the header of a table, such as |---|:-:|.
    [GeneratedRegex(@"^ {0,3}\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$")]
    private static partial Regex TableRule();

    /// <summary>The words of <paramref name="markdown"/> without its symbols, as <see cref="RenderInlines"/> shows them.</summary>
    public static string PlainText(string? markdown) => PlainText(new MarkdownRenderer(NoLinks.Instance).RenderInlines(markdown));

    /// <summary>The words of rendered inlines.</summary>
    internal static string PlainText(IEnumerable<WpfInline> inlines)
    {
        var text = new StringBuilder();
        Append(inlines, text);
        return text.ToString();
    }

    private static void Append(IEnumerable<WpfInline> inlines, StringBuilder text)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case Run run:
                    text.Append(run.Text);
                    break;
                case LineBreak:
                    text.Append('\n');
                    break;
                case Span span:
                    Append(span.Inlines, text);
                    break;
            }
        }
    }

    private WpfBlock? ToBlock(MdBlock block)
    {
        switch (block)
        {
            case ListBlock list:
                var wpfList = new List
                {
                    MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                };
                if (list.IsOrdered && int.TryParse(list.OrderedStart, out var start) && start > 0)
                {
                    wpfList.StartIndex = start;
                }

                foreach (var item in list.OfType<ListItemBlock>())
                {
                    var listItem = new ListItem();
                    foreach (var child in item)
                    {
                        if (ToBlock(child) is { } wpf)
                        {
                            listItem.Blocks.Add(wpf);
                        }
                    }

                    wpfList.ListItems.Add(listItem);
                }

                return wpfList;
            case ContainerBlock container:
                // A quote and other containers: their blocks, without their own look.
                var section = new Section();
                foreach (var child in container)
                {
                    if (ToBlock(child) is { } wpf)
                    {
                        section.Blocks.Add(wpf);
                    }
                }

                return section.Blocks.Count > 0 ? section : null;
            case LeafBlock leaf when Inlines(leaf) is { } inlines:
                var paragraph = new Paragraph();
                paragraph.Inlines.AddRange(inlines);
                return paragraph;
            default:
                return null;
        }
    }

    // A block flattened into the inlines of one TextBlock; indent is the marker indent of a nested list.
    private void AddFlat(MdBlock block, List<WpfInline> inlines, string indent)
    {
        switch (block)
        {
            case ListBlock list:
                var number = list.IsOrdered && int.TryParse(list.OrderedStart, out var start) ? start : 1;
                var firstItem = true;
                foreach (var item in list.OfType<ListItemBlock>())
                {
                    if (!firstItem)
                    {
                        inlines.Add(new LineBreak());
                    }

                    firstItem = false;
                    inlines.Add(new Run(indent + (list.IsOrdered ? $"{number++}. " : "• ")));
                    var first = true;
                    foreach (var child in item)
                    {
                        if (!first)
                        {
                            inlines.Add(new LineBreak());
                        }

                        AddFlat(child, inlines, indent + "    ");
                        first = false;
                    }
                }

                break;
            case ContainerBlock container:
                var firstChild = true;
                foreach (var child in container)
                {
                    if (!firstChild)
                    {
                        inlines.Add(new LineBreak());
                    }

                    AddFlat(child, inlines, indent);
                    firstChild = false;
                }

                break;
            case LeafBlock leaf when Inlines(leaf) is { } leafInlines:
                inlines.AddRange(leafInlines);
                break;
        }
    }

    // The inlines of a paragraph or heading; a code block's lines as plain text; null for a block that shows nothing.
    private List<WpfInline>? Inlines(LeafBlock leaf)
    {
        if (leaf is ParagraphBlock or HeadingBlock && leaf.Inline is { } inline)
        {
            return Map(inline);
        }

        if (leaf is ThematicBreakBlock or LinkReferenceDefinition || leaf.Lines.Count == 0)
        {
            return null;
        }

        // Code blocks and HTML blocks: their lines as they are written (markdown-subset).
        var lines = new List<WpfInline>();
        for (var k = 0; k < leaf.Lines.Count; k++)
        {
            if (k > 0)
            {
                lines.Add(new LineBreak());
            }

            lines.Add(new Run(leaf.Lines.Lines[k].Slice.ToString()));
        }

        return lines;
    }

    private List<WpfInline> Map(ContainerInline container)
    {
        var inlines = new List<WpfInline>();
        foreach (var inline in container)
        {
            inlines.Add(Map(inline));
        }

        return inlines;
    }

    private WpfInline Map(MdInline inline)
    {
        switch (inline)
        {
            case LiteralInline literal:
                return new Run(literal.Content.ToString());
            case CodeInline code:
                var run = new Run(code.Content);
                run.SetResourceReference(TextElement.FontFamilyProperty, "App.Font.Mono");
                run.SetResourceReference(TextElement.BackgroundProperty, "App.Brush.Sunken");
                return run;
            case EmphasisInline emphasis when emphasis.DelimiterCount >= 2:
                return Fill(new Bold(), emphasis);
            case EmphasisInline emphasis:
                return Fill(new Italic(), emphasis);
            case LinkInline { IsImage: false } link when WebAddress(link.Url) is { } url:
                return Link(Fill(new Hyperlink(), link), url);
            case AutolinkInline { IsEmail: false } auto when WebAddress(auto.Url) is { } url:
                return Link(new Hyperlink(new Run(auto.Url)), url);
            case AutolinkInline auto:
                return new Run(auto.Url);
            case LineBreakInline:
                // A line of the source stays a line, as the plain text showed it.
                return new LineBreak();
            case HtmlEntityInline entity:
                return new Run(entity.Transcoded.ToString());
            case HtmlInline html:
                return new Run(html.Tag);
            case ContainerInline other:
                // A relative link and other containers: their content as plain text (markdown-links).
                return Fill(new Span(), other);
            default:
                return new Run(inline.ToString());
        }
    }

    private T Fill<T>(T span, ContainerInline container)
        where T : Span
    {
        span.Inlines.AddRange(Map(container));
        return span;
    }

    private Hyperlink Link(Hyperlink link, string url)
    {
        link.NavigateUri = new Uri(url);
        link.ToolTip = url;
        link.SetResourceReference(TextElement.ForegroundProperty, "App.Brush.Running");
        link.Click += (_, _) => _links.Open(url);
        return link;
    }

    // Only absolute http and https addresses are links (markdown-links).
    private static string? WebAddress(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? url
            : null;

    // Plain text needs no links.
    private sealed class NoLinks : ILinkOpener
    {
        public static readonly NoLinks Instance = new();

        public bool Open(string url) => false;
    }
}
