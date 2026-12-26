using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>Where a line that is still being written ends, and what is code (last-line-text decision).</summary>
public sealed class LastLineRuleTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    private static string? Of(string text, bool isComplete = false) =>
        LastLine.Of(new Transcript(Guid.Empty, [new AgentMessage(1, At, text, isComplete)], true, true, null, At))?.Text;

    [Theory]
    [InlineData("Read it. Now src/a.cs and v1.2 of", "Read it.")]
    [InlineData("說「好。」然後", "說「好。」")]
    [InlineData("**完成。** 接著", "完成。")]
    [InlineData("still writing", null)]
    public void ALineBeingWritten_EndsAtItsLastSentenceMark(string text, string? line) => Assert.Equal(line, Of(text));

    [Theory]
    [InlineData("before\n```\ncode\n", "before")]
    [InlineData("before\n````\n```\ncode\n```\n````\n", "before")]
    [InlineData("before\n- item\n  ```sh\n  run\n  ```\n", "item")]
    [InlineData("before\n~~~\ncode\n~~~\nafter\n", "after")]
    [InlineData("| a | b |\n|---|---|\n\n---\n", "| a | b |")]
    public void CodeAndMarksAlone_AreNoLine(string text, string line) => Assert.Equal(line, Of(text, isComplete: true));
}
