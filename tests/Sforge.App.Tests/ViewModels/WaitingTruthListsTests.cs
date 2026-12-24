using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>總覽 and 工作區 say what waits, since when, and what only stopped, and keep their rows in place while in use.</summary>
public sealed class WaitingTruthListsTests : IDisposable
{
    private readonly OneListHarness _h = new();

    public void Dispose() => _h.Dispose();

    private void Stop(string repository, string workspace, string text = "I compared two ways.\n\nWhich one do you want?") => EndWith(_h.Agent(repository, workspace), text);

    private void EndWith(Guid session, string text)
    {
        _h.Hub.Apply(new MessageSent(session, "go", Now));
        _h.Hub.Apply(new ChatEventReceived(new AssistantText(session, text), Now));
        _h.Hub.Apply(new ChatEventReceived(new TurnCompleted(session, "success", false, text, 0.1m, 0.1m), Now));
    }

    private void Ask(string repository, string workspace, int minutesAgo)
    {
        var session = _h.Agent(repository, workspace);
        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(session, "p-" + workspace, "dotnet test", PermissionRisk.Normal), Now.AddMinutes(-minutesAgo)));
    }

    private OverviewWorkspace Row(string id) => Assert.Single(_h.Overview.Workspaces, r => r.Id == id);

    [Fact]
    [Trait("AC", "waiting-truth.text-question")]
    public async Task InAGroup_AStoppedAgentsRow_IsNeutral_WithItsLastLine_BetweenWhatWaitsAndWhatRuns()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("run") { Activity = AgentActivity.Running, At = Now }, new Shop("stopped"));
        _h.Put(B, new Shop("decide") { Questions = 1 });
        _h.Put(C);
        Stop(A, "stopped");

        Assert.Equal(["decide", "stopped", "run"], _h.Overview.Workspaces.Select(r => r.Id));
        var row = Row("stopped");
        Assert.Equal(("停下來了", "Which one do you want?", false, true), (row.StateText, row.LastText, row.IsWaiting, row.CanDismiss));
        Assert.Equal((1, 1), (_h.Overview.WaitingCount, _h.Rail("NavOverview").Count));

        _h.Overview.DismissCommand.Execute(row);
        Assert.Equal(("idle", null, false), (Row("stopped").StateKey, Row("stopped").LastText, Row("stopped").CanDismiss));
    }

    [Fact]
    [Trait("AC", "waiting-truth.text-question")]
    public async Task InASingleRepository_TheStoppedOnesAreAGroupAfterWhatWaits()
    {
        await _h.OpenSingleAsync();
        _h.Put(A, new Shop("run") { Activity = AgentActivity.Running, At = Now }, new Shop("stopped"), new Shop("decide") { Questions = 1 });
        Stop(A, "stopped");

        Assert.Equal(["waiting", "paused", "running"], _h.Workspaces.Groups.Select(g => g.Key));
        var row = Assert.Single(_h.Workspaces.Groups[1].Rows);
        Assert.Equal(("stopped", "Which one do you want?", true), (row.Id, row.LastText, row.CanDismiss));
        Assert.Equal(1, _h.Rail("NavWorkspaces").Count);
    }

    [Fact]
    [Trait("AC", "waiting-truth.new-task")]
    public async Task ANewTaskThatStoppedWithText_IsStopped_AndNotCounted_AFailedOneIs()
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Put(C);
        var stopped = _h.Chat(A, "Add an option", newTask: true);
        EndWith(stopped, "Which option?");
        var failed = _h.Chat(A, "Add another", newTask: true);
        _h.Fail(failed);

        var rows = _h.Overview.Workspaces.ToDictionary(r => r.SessionId!.Value);
        Assert.Equal(("停下來了", "Which option?", false), (rows[stopped].StateText, rows[stopped].LastText, rows[stopped].IsWaiting));
        Assert.True(rows[failed].IsWaiting);
        Assert.Equal(1, _h.Overview.WaitingCount);
    }

    [Fact]
    [Trait("AC", "waiting-truth.order")]
    public async Task WaitingRows_SayHowLong_LongestFirstAcrossRepositories_AndAnUnknownStartSaysNothing()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("young"), new Shop("now"), new Shop("unknown") { Activity = AgentActivity.Waiting });
        _h.Put(B, new Shop("old"));
        _h.Put(C);
        Ask(A, "young", 4);
        Ask(A, "now", 0);
        Ask(B, "old", 26);

        Assert.Equal(["old", "young", "now", "unknown"], _h.Overview.Workspaces.Select(r => r.Id));
        Assert.Equal(["已等 26 分鐘", "已等 4 分鐘", "剛剛開始等", string.Empty], _h.Overview.Workspaces.Select(r => r.Ago ?? string.Empty));
        var listed = _h.Workspaces.Repositories.SelectMany(r => r.Groups).SelectMany(g => g.Rows).ToDictionary(r => r.Id, r => r.TimeText);
        Assert.Equal(("已等 26 分鐘", "已等 4 分鐘", null), (listed["old"], listed["young"], listed["unknown"]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "waiting-truth.no-reorder")]
    public async Task WhileTheOverviewIsInUse_TheRowsStay_AndTakeTheirPlacesAfterwards(bool byButton)
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("one"), new Shop("two"), new Shop("three"));
        _h.Put(B);
        _h.Put(C);
        Assert.Equal(["one", "two", "three"], _h.Overview.Workspaces.Select(r => r.Id));

        _h.Overview.IsListInUse = true;
        Assert.False(_h.Overview.HasNewOrder);
        Ask(A, "three", 1);
        Assert.Equal(["one", "two", "three"], _h.Overview.Workspaces.Select(r => r.Id));
        Assert.True(Row("three").IsWaiting);
        Assert.True(_h.Overview.HasNewOrder);

        // A row that ended goes, a new one comes last (hold-details).
        _h.Put(A, new Shop("one"), new Shop("three"), new Shop("new") { Questions = 1 });
        Assert.Equal(["one", "three", "new"], _h.Overview.Workspaces.Select(r => r.Id));

        if (byButton)
        {
            _h.Overview.ApplyOrderCommand.Execute(null);
        }
        else
        {
            _h.Overview.IsListInUse = false;
        }

        Assert.Equal(["three", "new", "one"], _h.Overview.Workspaces.Select(r => r.Id));
        Assert.False(_h.Overview.HasNewOrder);
    }

    [Fact]
    [Trait("AC", "waiting-truth.no-reorder")]
    public async Task WhileTheWorkspacesAreInUse_ARowStaysInItsGroup()
    {
        await _h.OpenSingleAsync();
        _h.Put(A, new Shop("one") { Activity = AgentActivity.Running, At = Now }, new Shop("two") { Activity = AgentActivity.Running, At = Now.AddMinutes(-1) });
        _h.Workspaces.IsListInUse = true;

        Ask(A, "two", 1);

        var group = Assert.Single(_h.Workspaces.Groups);
        Assert.Equal(["one", "two"], group.Rows.Select(r => r.Id));
        Assert.True(group.Rows[1].IsWaiting);
        Assert.True(_h.Workspaces.HasNewOrder);

        _h.Workspaces.ApplyOrderCommand.Execute(null);
        Assert.Equal(["waiting", "running"], _h.Workspaces.Groups.Select(g => g.Key));
        Assert.False(_h.Workspaces.HasNewOrder);
    }

    [Fact]
    [Trait("AC", "waiting-truth.quiet-texts")]
    public async Task WithOnlyStoppedRows_NothingSaysThatNothingWaits_AndNoNumberShows()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("stopped"));
        _h.Put(B, new Shop("idle"));
        _h.Put(C);
        Stop(A, "stopped");

        Assert.Equal((0, null, null), (_h.Overview.WaitingCount, _h.Overview.WaitingText, _h.Overview.NothingWaitingText));
        Assert.Equal(["1 件停下來了", "沒有事等你", "沒有事等你"], _h.Overview.Repositories.Select(r => r.StateText));
        Assert.False(_h.Rail("NavOverview").HasCount);
        Assert.Null(_h.Workspaces.NothingWaitingText);
        Assert.Contains("1 停下來了", _h.Workspaces.Repositories[0].OtherCountsText, StringComparison.Ordinal);
    }
}

/// <summary>The issues of 總覽: what could not be read is not said to be empty.</summary>
public sealed class WaitingTruthIssuesTests : IDisposable
{
    private readonly GroupHarness _h = new();

    public WaitingTruthIssuesTests()
    {
        _h.Open.Open(GroupHarness.Group);
        _h.Open.Enter(GroupHarness.A);
        _h.Hub.Apply(new RepositoryOpened(GroupHarness.A, GroupHarness.Now));
        _h.Hub.Apply(new WorkspacesListed([], GroupHarness.Now));
        _h.Read(GroupHarness.B, []);
        _h.Read(GroupHarness.C, []);
    }

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "waiting-truth.issues-unread")]
    public async Task NoOpenIssue_IsOnlySaidWhenEveryRepositoryWasRead()
    {
        _h.Issues.Results[GroupHarness.C] = CliResult<IssueList>.Failed("gh is not logged in");
        await _h.Overview.ShowAsync();
        Assert.Equal("讀不到 c 的 issue：gh is not logged in", _h.Overview.IssuesError);
        Assert.Null(_h.Overview.IssuesEmptyText);

        _h.Issues.Results.Remove(GroupHarness.C);
        await _h.Overview.RefreshCommand.ExecuteAsync(null);
        Assert.Null(_h.Overview.IssuesError);
        Assert.Equal("這一組沒有 open issue。", _h.Overview.IssuesEmptyText);
        Assert.Equal("0", _h.Overview.IssueCountText);
    }

    [Fact]
    [Trait("AC", "waiting-truth.quiet-texts")]
    public async Task WhenNoIssuesCouldBeRead_NoNumberShows()
    {
        foreach (var repository in (string[])[GroupHarness.A, GroupHarness.B, GroupHarness.C])
        {
            _h.Issues.Results[repository] = CliResult<IssueList>.Failed("offline");
        }

        await _h.Overview.ShowAsync();

        Assert.NotNull(_h.Overview.IssuesError);
        Assert.Null(_h.Overview.IssueCountText);
    }
}
