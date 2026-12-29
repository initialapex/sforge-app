using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.PermissionCardHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What a failed agent left behind, on the banner and in the conversation (failure-last-line, failure-places).</summary>
public sealed class FailureOutputTests
{
    private const string Tail = "first\nsecond\nError: connect ETIMEDOUT\n\n";

    private readonly PermissionCardHarness _h = new();

    private void Fail(string? tail, int exitCode = 1) =>
        _h.H.Hub.Apply(new AgentSessionEnded(S, false, exitCode, tail, DetailHarness.Now));

    [Fact]
    [Trait("AC", "failure-output.banner")]
    public void TheBanner_ShowsTheExitCode_AndTheLastLineThatIsNotEmpty()
    {
        Fail(Tail);

        var failure = Assert.IsType<FailureOutputViewModel>(_h.Page().Failure);

        Assert.Equal(
            ("exit code 1", "最後的輸出", "Error: connect ETIMEDOUT", null),
            (failure.ExitCodeText, failure.LastOutputLabel, failure.LastLine, failure.NoOutputText));
    }

    [Fact]
    [Trait("AC", "failure-output.banner")]
    public void TheWholeTail_Unfolds_CanBeCopied_AndFoldsAgain()
    {
        Fail(Tail);
        var failure = Assert.IsType<FailureOutputViewModel>(_h.Page().Failure);
        Assert.Equal((false, "顯示更多輸出"), (failure.IsExpanded, failure.ToggleText));

        failure.ToggleCommand.Execute(null);

        Assert.Equal((true, "收合"), (failure.IsExpanded, failure.ToggleText));
        Assert.Equal(["first", "second", "Error: connect ETIMEDOUT"], failure.Output!.TrimEnd().Split('\n'));
        failure.CopyCommand.Execute(null);
        Assert.Equal(failure.Output, _h.Clipboard.Text);

        failure.ToggleCommand.Execute(null);
        Assert.False(failure.IsExpanded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\n")]
    [Trait("AC", "failure-output.banner")]
    public void WithoutOutput_TheBannerSaysSo(string? tail)
    {
        Fail(tail, -1073741510);

        var failure = Assert.IsType<FailureOutputViewModel>(_h.Page().Failure);

        Assert.Equal(("exit code -1073741510", "沒有留下任何輸出。", null), (failure.ExitCodeText, failure.NoOutputText, failure.LastLine));
    }

    [Fact]
    [Trait("AC", "failure-output.banner")]
    public async Task ARestartThatFailsToo_LeavesBothMessages()
    {
        Fail(Tail);
        var page = _h.Page(sessions: new FailingRestart());

        await page.RestartAgentCommand.ExecuteAsync(null);

        Assert.Contains("sforge.exe is missing", page.RestartError, StringComparison.Ordinal);
        Assert.Equal("Error: connect ETIMEDOUT", page.Failure?.LastLine);
    }

    [Fact]
    [Trait("AC", "failure-output.chat")]
    public void TheConversation_GetsTheLastLineAndTheWholeTail()
    {
        var entry = ChatFailure(new(ChatHarness.SA, false, 1, Tail, ChatHarness.Now));

        Assert.Equal((EntryKind.Failure, "Error: connect ETIMEDOUT", null), (entry.Kind, entry.LastLine, entry.NoOutputText));
        Assert.Equal(["first", "second", "Error: connect ETIMEDOUT"], entry.Detail!.TrimEnd().Split('\n'));
    }

    [Fact]
    [Trait("AC", "failure-output.chat")]
    public void TheConversation_SaysWhenNothingWasLeft()
    {
        var entry = ChatFailure(new(ChatHarness.SA, false, -1073741510, "", ChatHarness.Now));

        Assert.Equal(("沒有留下任何輸出。", null), (entry.NoOutputText, entry.LastLine));
    }

    [Fact]
    [Trait("AC", "failure-output.chat")]
    public void AClaudeThatCouldNotStart_ReadsAsBefore()
    {
        var entry = ChatFailure(new(ChatHarness.SA, false, -1, "claude was not found", ChatHarness.Now));

        Assert.Contains("claude was not found", entry.Text, StringComparison.Ordinal);
        Assert.Equal((null, null, null), (entry.Detail, entry.LastLine, entry.NoOutputText));
    }

    private static EntryView ChatFailure(AgentSessionEnded ended)
    {
        using var h = new ChatHarness();
        h.Open(ChatHarness.SA, ChatHarness.A);
        h.Panel.Show(ChatHarness.A);
        h.Hub.Apply(ended);
        return h.Entries.Single(e => e.Kind == EntryKind.Failure);
    }

    private sealed class FailingRestart : IAgentSessions
    {
        public Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
            Task.FromException(new InvalidOperationException("sforge.exe is missing"));

        public bool AnswerPermission(string requestId, Sforge.App.Core.Permissions.PermissionAnswer answer) => true;

        public Task EndWorkspaceSessionAsync(string workspaceId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
