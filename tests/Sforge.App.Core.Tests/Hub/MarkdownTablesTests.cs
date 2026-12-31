using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

public sealed class MarkdownTablesTests
{
    [Theory]
    [InlineData("| a | b |\n|---|:-:|\n| 1 | 2 |", "a · b\n1 · 2")]
    [InlineData("a | b\n--|--\n1 | 2", "a · b\n1 · 2")]
    [InlineData("Intro:\r\n| a | b |\r\n|---|---|\r\n| 1 | 2 |\r\n\r\nx | y", "Intro:\na · b\n1 · 2\n\nx | y")]
    [InlineData("| a | b |\n|---|---|\n| **x** | `c\\|d` |\n| e\\|f | `g|h` |", "a · b\n**x** · `c|d`\ne|f · `g|h`")]
    [InlineData("| # | b |\n|---|---|\n| - | 1 |\n| 2. | 3 |\n| **x** |  |", "\\# · b\n\\- · 1\n2\\. · 3\n**x** · ")]
    [InlineData("```\n| a | b |\n|---|---|\n```", "```\n| a | b |\n|---|---|\n```")]
    [InlineData("One | two\n---\nThree | four", "One | two\n---\nThree | four")]
    [InlineData("| a |\n|---|\n| 1 |\nEnd\nx | y", "a\n1\nEnd\nx | y")]
    [InlineData("```\n| a |\n```\n|---|", "```\n| a |\n```\n|---|")]
    [InlineData("", "")]
    public void Flatten_ChangesOnlyTables(string markdown, string flat) => Assert.Equal(flat, MarkdownTables.Flatten(markdown));

    [Theory]
    [InlineData("Intro:\n| a | b |\n|---|---|", "Intro:\n\n| a | b |\n|---|---|")]
    [InlineData("| a |\n|---|\n| 1 |\nEnd", "| a |\n|---|\n| 1 |\n\nEnd")]
    [InlineData("Intro:\n\n| a |\n|---|\n| 1 |\n\nEnd\n", "Intro:\n\n| a |\n|---|\n| 1 |\n\nEnd\n")]
    [InlineData("| a | b |\n|---|---|\n|---|---|", "| a | b |\n|---|---|\n|---|---|")]
    [InlineData("```\nx\n| a |\n|---|\n```", "```\nx\n| a |\n|---|\n```")]
    public void Apart_PutsBlankLinesAroundATable(string markdown, string apart) => Assert.Equal(apart, MarkdownTables.Apart(markdown));
}
