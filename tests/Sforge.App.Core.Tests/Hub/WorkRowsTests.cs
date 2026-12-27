using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The one rule of what waits (one-waiting-rule), from a snapshot.</summary>
public sealed class WorkRowsTests
{
    private const string Other = @"C:\work\other";

    private static HubState Listed(params WorkspaceInfo[] workspaces) =>
        HubState.Empty with { RepositoryPath = Repo, Loaded = true, Workspaces = workspaces };

    [Fact]
    [Trait("AC", "overview.order")]
    public void StoppedComesFirst_ThenToDecide_ThenToClose_ThenWorking_ThenIdle()
    {
        var failed = Guid.NewGuid();
        var state = Listed(Ws("idle"), Ws("run", "implement", AgentActivity.Running, Now), Ws("merged", "pr"), Ws("decide"), Ws("stopped")) with
        {
            Merged = ["merged"],
            Details = new Dictionary<string, WorkspaceDetail>(StringComparer.Ordinal)
            {
                ["decide"] = new("decide", ReqWithOneQuestion, null, Now, null),
            },
            Sessions = [new AgentSessionInfo(failed, "stopped", "stopped-lead", AgentSessionState.Failed, 1, "boom", Now)],
        };

        var rows = WorkRows.Of(state);

        Assert.Equal(
            [("stopped", InboxSectionKey.Stops), ("decide", InboxSectionKey.Decide), ("merged", InboxSectionKey.Close), ("run", null), ("idle", (InboxSectionKey?)null)],
            rows.Select(r => (r.WorkspaceId!, r.Section)));
        Assert.IsType<FailedSessionItem>(rows[0].Item);
        Assert.Equal(3, rows.Count(r => r.IsWaiting));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [Trait("AC", "workspaces.pending")]
    public void ANewTaskThatFailed_AndWasTakenOffTheList_IsNoRow(bool isRemoved, int rows)
    {
        var state = Listed() with
        {
            Sessions = [new AgentSessionInfo(Guid.NewGuid(), null, "chat", AgentSessionState.Failed, 1, "boom", Now) { IsChat = true, IsNewTask = true, HiddenFromPending = isRemoved }],
        };

        Assert.Equal(rows, WorkRows.Of(state).Count(r => r.IsWaiting));
    }

    [Fact]
    [Trait("AC", "waiting.counts")]
    public void AWorkspaceWithSeveralMatters_AndAChat_AreOneRowEach_InTheGroupsOrder()
    {
        var lead = Guid.NewGuid();
        var chat = Guid.NewGuid();
        var state = Listed(Ws("decide")) with
        {
            Merged = ["decide"],
            Details = new Dictionary<string, WorkspaceDetail>(StringComparer.Ordinal) { ["decide"] = new("decide", ReqWithOneQuestion, null, Now, null) },
            Sessions =
            [
                new AgentSessionInfo(lead, "decide", "decide-lead", AgentSessionState.Failed, 1, "boom", Now),
                new AgentSessionInfo(chat, null, "chat", AgentSessionState.Failed, 1, "boom", Now) { IsChat = true },
            ],
        };

        var rows = WorkRows.Of(state, [Other, Repo]);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal((Repo, true), (r.Repository, r.Row.IsWaiting)));
        var workspace = Assert.Single(rows, r => r.Row.Kind == WorkRowKind.Workspace).Row;
        Assert.IsType<FailedSessionItem>(workspace.Item);
        Assert.Equal([typeof(DecisionGroupItem), typeof(CloseItem)], workspace.Others.Select(i => i.GetType()));
        Assert.Equal(chat, Assert.Single(rows, r => r.Row.Kind == WorkRowKind.Chat).Row.SessionId);
    }

    private static ReqView ReqWithOneQuestion => new(
        "req.md",
        new Dictionary<string, string> { ["base"] = "develop" },
        "goal",
        [],
        [],
        [new OpenView("q1", "Question?", ["yes", "no"], null, null, null, null, null, new Dictionary<string, string>())],
        new ProgressView([], null, 0, 0));
}
