using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>再試一次 of a new task whose claude never answered sends its first message again (retry-resend).</summary>
public sealed class RetryResendTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    private readonly ConversationFixture _f = new();

    private int FirstMessages(Guid id, string text) =>
        _f.Hub.State.Transcripts[id].Entries.OfType<DeveloperMessage>().Count(m => m.Text == text);

    private async Task EndWithoutAnswerAsync()
    {
        _f.Claude.Raise(new SessionEnded(_f.Claude.SessionId, false, 1, "not logged in"));
        await _f.Claude.Completion.WaitAsync(Limit);
    }

    [Fact]
    [Trait("AC", "workspaces.pending-retry-resend")]
    public async Task RetryOfAnIssueTaskThatNeverAnswered_SendsTheFirstMessageAgain_Once()
    {
        var message = NewTaskPrompt.ComposeForIssue(12, "Crash on reconnect");
        var id = (await _f.Conversations.StartIssueTaskAsync(12, "Crash on reconnect")).GetValueOrDefault();
        await EndWithoutAnswerAsync();

        await _f.Sessions.RestartAsync(id).WaitAsync(Limit);

        Assert.Equal(2, _f.Launcher.Created.Count);
        Assert.Equal([message], _f.Launcher.Created[1].Sent);
        Assert.Equal(1, FirstMessages(id, message));
    }

    [Fact]
    [Trait("AC", "workspaces.pending-retry-resend")]
    public async Task RetryOfANewTaskThatNeverAnswered_SendsTheFirstMessageAgain()
    {
        var message = NewTaskPrompt.Compose("把 README 的標題改成中文");
        var id = (await _f.Conversations.StartNewTaskAsync("把 README 的標題改成中文")).GetValueOrDefault();
        await EndWithoutAnswerAsync();

        await _f.Sessions.RestartAsync(id).WaitAsync(Limit);

        Assert.Equal([message], _f.Launcher.Created[1].Sent);
        Assert.Equal(1, FirstMessages(id, message));
    }

    [Fact]
    [Trait("AC", "workspaces.pending-retry-resend")]
    public async Task RetryOfATaskWhoseClaudeAnswered_SendsNothing()
    {
        var id = (await _f.Conversations.StartIssueTaskAsync(12, "Crash on reconnect")).GetValueOrDefault();
        await _f.AnswerAndEndAsync().WaitAsync(Limit);

        await _f.Sessions.RestartAsync(id).WaitAsync(Limit);

        Assert.Equal(2, _f.Launcher.Created.Count);
        Assert.Empty(_f.Launcher.Created[1].Sent);
    }
}
