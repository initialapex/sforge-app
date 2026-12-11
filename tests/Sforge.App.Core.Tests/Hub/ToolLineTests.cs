using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>What the one line of a tool call says (tool-line decision).</summary>
public sealed class ToolLineTests
{
    private static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    [Theory]
    [InlineData("Bash", """{"command":"dotnet test","description":"Run tests"}""", "dotnet test")]
    [InlineData("PowerShell", """{"command":"Get-Item x"}""", "Get-Item x")]
    [InlineData("Read", """{"file_path":"C:\\a.cs","limit":10}""", @"C:\a.cs")]
    [InlineData("Write", """{"file_path":"C:\\a.cs","content":"x"}""", @"C:\a.cs")]
    [InlineData("Edit", """{"file_path":"C:\\a.cs","old_string":"x"}""", @"C:\a.cs")]
    [InlineData("Grep", """{"pattern":"foo.*","path":"src"}""", "foo.*")]
    [InlineData("Glob", """{"pattern":"**/*.cs"}""", "**/*.cs")]
    [InlineData("WebFetch", """{"url":"https://example.com","prompt":"x"}""", "https://example.com")]
    [InlineData("Task", """{"description":"Find callers","prompt":"x"}""", "Find callers")]
    [InlineData("Agent", """{"description":"Find callers","prompt":"x"}""", "Find callers")]
    [InlineData("mcp__x__y", """{"command":"not shown"}""", null)]
    [InlineData("Bash", """{"command":5}""", null)]
    [InlineData("Read", "[]", null)]
    [Trait("AC", "transcript.tool-line")]
    public void MainArgument_IsTheToolsOwn(string tool, string input, string? expected) =>
        Assert.Equal(expected, TranscriptReducer.MainArgument(tool, Json(input)));

    [Fact]
    [Trait("AC", "transcript.tool-line")]
    public void LongOutput_KeepsItsLast200Lines()
    {
        var hub = new ForgeHub(null);
        hub.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));
        hub.Apply(new ChatEventReceived(new ToolCalled(S1, "t", "Bash", Json("""{"command":"x"}""")), Now));

        hub.Apply(new ChatEventReceived(new ToolResult(S1, "t", string.Join('\n', Enumerable.Range(1, 300)), false), Now));

        var lines = Assert.IsType<ToolCallEntry>(Assert.Single(hub.State.Transcripts[S1].Entries)).Output!.Split('\n');
        Assert.Equal(200, lines.Length);
        Assert.Equal("101", lines[0]);
        Assert.Equal("300", lines[^1]);
    }
}
