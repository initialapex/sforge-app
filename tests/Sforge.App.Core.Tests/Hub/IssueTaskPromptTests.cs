using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The first message of a task started from an issue (start-from-issue, issue-session-link).</summary>
public sealed class IssueTaskPromptTests
{
    private const string Title = "Crash on reconnect";

    private readonly ConversationFixture _f = new();

    [Fact]
    [Trait("AC", "issues.task-prompt")]
    public void ComposeForIssue_StartsLikeANewTask_AndAsksForTheIssueCommands()
    {
        var message = NewTaskPrompt.ComposeForIssue(12, Title);

        Assert.StartsWith(NewTaskPrompt.Compose(string.Empty), message, StringComparison.Ordinal);
        Assert.Contains("sforge start --issue 12", message, StringComparison.Ordinal);
        Assert.Contains("sforge issue show 12", message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "issues.task-prompt")]
    public void RequestOf_AnIssueTask_IsNumberAndTitle()
    {
        Assert.Equal("#12 Crash on reconnect", NewTaskPrompt.RequestOf(NewTaskPrompt.ComposeForIssue(12, Title)));
    }

    [Fact]
    [Trait("AC", "issues.task-prompt")]
    public void IssueOf_GivesTheNumber_OnlyForAnIssueTask()
    {
        Assert.Equal(12, NewTaskPrompt.IssueOf(NewTaskPrompt.ComposeForIssue(12, Title)));
        Assert.Equal(1234, NewTaskPrompt.IssueOf(NewTaskPrompt.ComposeForIssue(1234, "Title with #5 in it")));
        Assert.Null(NewTaskPrompt.IssueOf(NewTaskPrompt.Compose("fix #12 please, sforge start --issue 12")));
        Assert.Null(NewTaskPrompt.IssueOf("#12 Crash on reconnect"));
    }

    [Fact]
    [Trait("AC", "issues.task-prompt")]
    public async Task StartIssueTask_StartsANewTaskChat_WithTheIssueMessage()
    {
        var id = await _f.Conversations.StartIssueTaskAsync(12, Title);

        Assert.NotNull(id);
        var claude = Assert.Single(_f.Launcher.Created);
        Assert.Equal((id.Value, Repo), (claude.Spec.SessionId, claude.Spec.WorkingDirectory));
        Assert.Equal(NewTaskPrompt.ComposeForIssue(12, Title), Assert.Single(claude.Sent));
        var session = Assert.Single(_f.Hub.State.Sessions, s => s.SessionId == id.Value);
        Assert.Equal(((string?)null, true, true), (session.WorkspaceId, session.IsChat, session.IsNewTask));
    }
}
