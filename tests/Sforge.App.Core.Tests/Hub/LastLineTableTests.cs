using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>A row of a table as the one line that stands for a text: its cells, without pipes and without the rule.</summary>
public sealed class LastLineTableTests
{
    private const string Table = "| Part | Days |\n|------|------|\n| CLI `hex\\|bin` | 1 |";
    private static readonly DateTimeOffset At = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    private static string? Of(string text, bool isComplete) =>
        LastLine.Of(new Transcript(Guid.Empty, [new AgentMessage(1, At, text, isComplete)], true, true, null, At))?.Text;

    [Theory]
    [InlineData("Estimate:\n" + Table, true)]
    [InlineData("Estimate:\r\n| Part | Days |\r\n|---|---|\r\n| CLI hex\\|bin | 1 |\r\n", true)]
    [InlineData("Estimate:\n" + Table + "\nThe next row is", false)]
    [InlineData("- Run:\n  - ```\n    one\n    ```\n\n" + Table, true)]
    [Trait("AC", "summary-marks.last-line")]
    public void TheLastRow_IsItsCells(string text, bool isComplete) => Assert.Equal("CLI hex|bin · 1", Of(text, isComplete));

    [Fact]
    [Trait("AC", "summary-marks.first-line")]
    public void AResultThatBeginsWithATable_IsItsFirstRow() => Assert.Equal("Part · Days", LastLine.FirstOf("## Result\n\n" + Table));
}
