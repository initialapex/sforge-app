using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>工作區 says what waits, since when, and what only stopped, and keeps its rows in place while in use.</summary>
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

    private WorkspaceRowViewModel Row(string id) => Assert.Single(_h.Workspaces.Rows(), r => r.Id == id);

    [Fact]
    [Trait("AC", "waiting-truth.text-question")]
    public async Task InAGroup_AStoppedAgentsRow_IsNeutral_WithItsLastLine_BelowWhatWaitsAndAboveWhatRuns()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("run") { Activity = AgentActivity.Running, At = Now }, new Shop("stopped"));
        _h.Put(B, new Shop("decide") { Questions = 1 });
        _h.Put(C);
        Stop(A, "stopped");

        Assert.Equal(["decide", "stopped", "run"], _h.Workspaces.Rows().Select(r => r.Id));
        var row = Row("stopped");
        Assert.Equal(("停下來了", "Which one do you want?", "Which one do you want?", false), (row.StateText, row.LastText, row.ReasonLine, row.IsWaiting));
        Assert.Equal((1, 1), (WorkRows.CountWaiting(_h.Hub.State), _h.Rail("NavWorkspaces").Count));

        _h.Detail.Open("stopped");
        _h.Detail.DismissFailureCommand.Execute(null);
        Assert.Equal(("idle", null, null), (Row("stopped").StateKey, Row("stopped").LastText, Row("stopped").ReasonLine));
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
        Assert.Equal(("stopped", "Which one do you want?"), (row.Id, row.LastText));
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

        var rows = _h.Workspaces.PendingRows().ToDictionary(r => r.SessionId);
        Assert.Equal(("停下來了", "Which option?", false), (rows[stopped].StateText, rows[stopped].LastText, rows[stopped].IsWaiting));
        Assert.True(rows[failed].IsWaiting);
        Assert.Equal(1, _h.Rail("NavWorkspaces").Count);
    }

    [Fact]
    [Trait("AC", "waiting-truth.order")]
    public async Task WaitingRows_SayHowLong_LongestFirst_AndAnUnknownStartSaysNothing()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("young"), new Shop("now"), new Shop("unknown") { Activity = AgentActivity.Waiting }, new Shop("old"));
        _h.Put(B);
        _h.Put(C);
        Ask(A, "young", 4);
        Ask(A, "now", 0);
        Ask(A, "old", 26);

        Assert.Equal(["old", "young", "now", "unknown"], _h.Workspaces.Rows().Select(r => r.Id));
        Assert.Equal(["已等 26 分鐘", "已等 4 分鐘", "剛剛開始等", null], _h.Workspaces.Rows().Select(r => r.TimeText));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "waiting-truth.no-reorder")]
    public async Task WhileTheListIsInUse_TheRowsStay_AndTakeTheirPlacesAfterwards(bool byButton)
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("one"), new Shop("two"), new Shop("three"));
        _h.Put(B);
        _h.Put(C);
        Assert.Equal(["one", "two", "three"], _h.Workspaces.Rows().Select(r => r.Id));

        _h.Workspaces.IsListInUse = true;
        Assert.False(_h.Workspaces.HasNewOrder);
        Ask(A, "three", 1);
        Assert.Equal(["one", "two", "three"], _h.Workspaces.Rows().Select(r => r.Id));
        Assert.True(Row("three").IsWaiting);
        Assert.True(_h.Workspaces.HasNewOrder);

        // A row that ended goes, a new one comes last (hold-details).
        _h.Put(A, new Shop("one"), new Shop("three"), new Shop("new") { Questions = 1 });
        Assert.Equal(["one", "three", "new"], _h.Workspaces.Rows().Select(r => r.Id));

        if (byButton)
        {
            _h.Workspaces.ApplyOrderCommand.Execute(null);
        }
        else
        {
            _h.Workspaces.IsListInUse = false;
        }

        Assert.Equal(["three", "new", "one"], _h.Workspaces.Rows().Select(r => r.Id));
        Assert.False(_h.Workspaces.HasNewOrder);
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

        Assert.All(_h.Status.Repositories, r => Assert.Equal((0, null), (r.WaitingCount, r.StateText)));
        Assert.False(_h.Rail("NavWorkspaces").HasCount);
        Assert.Null(_h.Workspaces.NothingWaitingText);
        _h.Workspaces.ToggleRepositoryCommand.Execute(_h.Workspaces.Repositories[0]);
        Assert.Contains("1 停下來了", _h.Workspaces.Repositories[0].CountsText, StringComparison.Ordinal);
    }
}
