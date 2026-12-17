using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using Sforge.App.Tests.Brand;
using Sforge.App.Views.Markdown;

namespace Sforge.App.Tests.Views;

/// <summary>
/// Markdown in one TextBlock (markdown-sections): the name UI Automation reads holds the words without the
/// markdown symbols; list items and paragraphs keep their own lines.
/// </summary>
public sealed class MarkdownTextTests
{
    [Fact]
    public void TextBlock_ShowsTheWords_WithoutTheSymbols() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var block = new TextBlock();

        MarkdownText.SetText(block, "**bold**, `code` and [a link](https://example.com)");

        Assert.Equal("bold, code and a link", new TextBlockAutomationPeer(block).GetName());
        Assert.Single(block.Inlines.OfType<Hyperlink>());
    });

    [Fact]
    public void PlainText_PutsListItemsAndParagraphsOnTheirOwnLines() =>
        Assert.Equal(
            "Intro\n• one\n• two **x**\n\nEnd",
            AppResources.Run(() => MarkdownRenderer.PlainText("Intro\n- one\n- two \\*\\*x\\*\\*\n\nEnd")));

    [Fact]
    public void PlainText_OfANumberedStep_KeepsItsNumber() =>
        Assert.Equal("2. Run `x`", AppResources.Run(() => MarkdownRenderer.PlainText("2. Run \\`x\\`")));
}
