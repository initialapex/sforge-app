using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>總覽 is one list: every workspace once, what waits on top with its reason and its actions.</summary>
public sealed class OneListOverviewTests : IDisposable
{
    private readonly OneListHarness _h = new();

    public void Dispose() => _h.Dispose();

    private OverviewWorkspace Row(string automationId) => Assert.Single(_h.Overview.Workspaces, r => r.AutomationId == automationId);

    [Fact]
    [Trait("AC", "overview.one-row")]
    public async Task AWorkspaceWithTwoMatters_IsOneRow_WithTheMostUrgentReason_AndTheRestBehindIt()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("a-run") { Activity = AgentActivity.Running, At = Now }, new Shop("a-idle"));
        _h.Put(B, new Shop("b-both") { Questions = 2 });
        _h.Put(C);
        _h.AskPermission(_h.Agent(B, "b-both"), "git push");

        Assert.Equal(
            ["OverviewWorkspace-tools-b-both", "OverviewWorkspace-app-a-run", "OverviewWorkspace-app-a-idle"],
            _h.Overview.Workspaces.Select(r => r.AutomationId));
        var both = Row("OverviewWorkspace-tools-b-both");
        Assert.True(both.IsWaiting);
        Assert.Equal(("等你允許：Bash · git push", "另有 2 待決定"), (both.ReasonText, both.OtherText));
        Assert.All(_h.Overview.Workspaces.Skip(1), r => Assert.Equal((false, null, null), (r.IsWaiting, r.ReasonText, r.OtherText)));
    }

    [Fact]
    [Trait("AC", "overview.order")]
    public async Task TheRowsAreInTheOrderOfUrgency_AndMoreCountsOnlyThoseThatDoNotWait()
    {
        await _h.OpenGroupAsync();
        _h.Put(
            A,
            [
                new Shop("a-merged", "pr") { Merged = true },
                new Shop("a-manual", "verify") { ManualCases = 3 },
                .. Enumerable.Range(1, 6).Select(i => new Shop("a-idle" + i)),
            ]);
        _h.Put(
            B,
            [
                .. Enumerable.Range(1, 5).Select(i => new Shop("b-run" + i) { Activity = AgentActivity.Running, At = Now }),
                new Shop("b-decide") { Questions = 1 },
                new Shop("b-stopped"),
            ]);
        _h.Put(C);
        _h.Fail(_h.Agent(B, "b-stopped"));

        Assert.Equal(
            [("b-stopped", "執行失敗（exit code 1）"), ("b-decide", null), ("a-manual", "還有 3 個 case 要你手動檢查"), ("a-merged", "分支已合併進 develop，可以收尾")],
            _h.Overview.Workspaces.TakeWhile(r => r.IsWaiting).Select(r => (r.Id, r.Id == "b-decide" ? null : r.ReasonText)));
        Assert.Equal([.. Enumerable.Repeat("running", 5), .. Enumerable.Repeat("idle", 3)], _h.Overview.Workspaces.Skip(4).Select(r => r.StateKey));
        Assert.Equal("再顯示 3 個", _h.Overview.MoreWorkspacesText);

        _h.Overview.ShowAllWorkspacesCommand.Execute(null);

        Assert.Equal(15, _h.Overview.Workspaces.Count);
        Assert.Equal("只顯示前 8 個", _h.Overview.MoreWorkspacesText);
    }

    [Fact]
    [Trait("AC", "overview.order")]
    public async Task MoreWaitingRowsThanTheListShows_AreAllShown()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, [.. Enumerable.Range(1, 10).Select(i => new Shop("a-wait" + i) { Questions = 1 }), .. Enumerable.Range(1, 9).Select(i => new Shop("a-idle" + i))]);
        _h.Put(B);
        _h.Put(C);

        Assert.Equal(10, _h.Overview.Workspaces.Count(r => r.IsWaiting));
        Assert.Equal(18, _h.Overview.Workspaces.Count);
        Assert.Equal("再顯示 1 個", _h.Overview.MoreWorkspacesText);
    }

    [Fact]
    [Trait("AC", "overview.chat-row")]
    public async Task ChatsWithoutAWorkspace_ThatWait_AndANewTaskThatAnswered_HaveARow()
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Put(C);
        var asks = _h.Chat(B, "Can the clock run at 1 MHz?");
        _h.AskPermission(asks, "idf.py monitor");
        var failed = _h.Chat(B, "Explain the build");
        _h.Fail(failed);
        var quiet = _h.Chat(B, "Nothing to answer here");
        _h.EndTurn(quiet);
        var task = _h.Chat(B, "Add an option", newTask: true);
        _h.EndTurn(task);

        Assert.Equal(3, _h.Overview.Workspaces.Count);
        var first = Row($"OverviewChat-tools-{asks}");
        Assert.Equal(
            ("Can the clock run at 1 MHz?", "對話 · 沒有工作區", "等你允許：Bash · idf.py monitor", true),
            (first.Title, first.KindText, first.ReasonText, first.IsWaiting));
        var second = Row($"OverviewChat-tools-{failed}");
        Assert.Equal(("對話 · 沒有工作區", "執行失敗（exit code 1）", true), (second.KindText, second.ReasonText, second.IsWaiting));

        // Its agent only answered: it has a row, but it does not wait (new-task-text).
        var pending = Row($"OverviewPending-tools-{task}");
        Assert.Equal(("Add an option", "新工作", false), (pending.Title, pending.KindText, pending.IsWaiting));
    }

    [Fact]
    [Trait("AC", "overview.row-actions")]
    public async Task Close_AsksInTheRow_AndRunsInTheRowsRepository()
    {
        const string RowId = "OverviewWorkspace-tools-same";
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("same"));
        _h.Put(B, new Shop("same", "pr") { Merged = true });
        _h.Put(C);
        Assert.True(Row(RowId).CanClose);
        Assert.False(Row("OverviewWorkspace-app-same").CanClose);

        _h.Overview.CloseCommand.Execute(Row(RowId));
        Assert.True(Row(RowId).IsConfirmingClose);
        Assert.Empty(_h.Closer.Closed);

        _h.Overview.CancelCloseCommand.Execute(Row(RowId));
        Assert.False(Row(RowId).IsConfirmingClose);
        Assert.Empty(_h.Closer.Closed);

        _h.Closer.Error = "the worktree is in use";
        _h.Overview.CloseCommand.Execute(Row(RowId));
        await _h.Overview.ConfirmCloseCommand.ExecuteAsync(Row(RowId));
        Assert.Equal("無法收尾：the worktree is in use", Row(RowId).CloseError);

        _h.Closer.Error = null;
        _h.Overview.CloseCommand.Execute(Row(RowId));
        await _h.Overview.ConfirmCloseCommand.ExecuteAsync(Row(RowId));

        Assert.Equal([(B, "same"), (B, "same")], _h.Closer.Closed);
        Assert.Equal(["OverviewWorkspace-app-same"], _h.Overview.Workspaces.Select(r => r.AutomationId));
        Assert.Equal(A, _h.Window.RepositoryPath);
    }

    [Fact]
    [Trait("AC", "overview.row-actions")]
    public async Task RestartAndDismiss_WorkOnTheRowsAgent_WithoutASwitch()
    {
        const string RowId = "OverviewWorkspace-tools-same";
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("same"));
        _h.Put(B, new Shop("same"));
        _h.Put(C);
        var own = _h.Agent(A, "same");
        _h.EndTurn(own);
        var failed = _h.Agent(B, "same");
        _h.Fail(failed);
        Assert.Equal((true, true), (Row(RowId).CanRestart, Row(RowId).CanDismiss));

        _h.Sessions.RestartError = "claude was not found";
        await _h.Overview.RestartCommand.ExecuteAsync(Row(RowId));
        Assert.Equal([failed], _h.Sessions.Restarts);
        Assert.Equal("無法重新啟動 agent：claude was not found", Row(RowId).RestartError);

        _h.Overview.DismissCommand.Execute(Row(RowId));

        Assert.False(Row(RowId).IsWaiting);
        Assert.Equal(AgentSessionState.Stopped, _h.Hub.State.Sessions.Single(s => s.SessionId == failed).State);
        Assert.Equal(AgentSessionState.Running, _h.Hub.State.Sessions.Single(s => s.SessionId == own).State);
        Assert.Equal(A, _h.Window.RepositoryPath);
    }

    // The phase of each workspace is one whose page opens on another tab by itself.
    public static TheoryData<string, DetailTab> Reasons => new()
    {
        { "permission", DetailTab.Summary },
        { "question", DetailTab.Summary },
        { "failure", DetailTab.Summary },
        { "terminal", DetailTab.Summary },
        { "close", DetailTab.Summary },
        { "decisions", DetailTab.Spec },
        { "spec-stop", DetailTab.Spec },
        { "mockup-stop", DetailTab.Sketch },
        { "manual", DetailTab.Checks },
    };

    [Theory]
    [MemberData(nameof(Reasons))]
    [Trait("AC", "overview.open-row")]
    public async Task AWaitingRow_OpensItsWorkspace_WhereTheReasonIsHandled(string reason, DetailTab expected)
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(C);
        _h.Put(B, reason switch
        {
            "terminal" => new Shop("w", "spec") { Activity = AgentActivity.Waiting, At = Now },
            "close" => new Shop("w", "pr") { Merged = true },
            "decisions" => new Shop("w") { Questions = 1 },
            "spec-stop" => new Shop("w") { Stop = ReviewStopKind.SpecFinal },
            "mockup-stop" => new Shop("w", "spec") { Stop = ReviewStopKind.Mockup },
            "manual" => new Shop("w", "pr") { ManualCases = 1 },
            _ => new Shop("w", "spec"),
        });
        if (reason is "permission" or "question" or "failure")
        {
            var session = _h.Agent(B, "w");
            Action<Guid> happen = reason == "permission" ? s => _h.AskPermission(s) : reason == "question" ? _h.AskQuestion : _h.Fail;
            happen(session);
        }

        var row = Row("OverviewWorkspace-tools-w");
        Assert.True(row.IsWaiting);

        row.OpenCommand.Execute(null);

        await Until(() => ReferenceEquals(_h.Shell.CurrentViewModel, _h.Detail));
        Assert.Equal(B, _h.Window.RepositoryPath);
        Assert.Equal(("w", expected), (_h.Detail.WorkspaceId, _h.Detail.SelectedTab));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("AC", "overview.open-row")]
    public async Task AChatAndANewTask_OpenTheChatsPage_Selected(bool newTask)
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Put(C);
        var session = _h.Chat(B, "Add an option", newTask);
        if (newTask)
        {
            _h.EndTurn(session);
        }
        else
        {
            _h.AskPermission(session);
        }

        Assert.Single(_h.Overview.Workspaces).OpenCommand.Execute(null);

        await Until(() => ReferenceEquals(_h.Shell.CurrentViewModel, _h.Chats));
        Assert.Equal(B, _h.Window.RepositoryPath);
        Assert.Equal(session, _h.Chats.Selected?.SessionId);
    }

    [Fact]
    [Trait("AC", "overview.states")]
    public async Task WhileReading_ItSaysSo_AndOnlyThenThatNothingWaits()
    {
        await _h.OpenGroupAsync();
        Assert.Equal("正在讀取 3 個 repo…", _h.Overview.LoadingText);
        Assert.Null(_h.Overview.NothingWaitingText);

        _h.Put(A, new Shop("a-idle"));
        _h.Put(B);
        _h.Put(C);

        Assert.Null(_h.Overview.LoadingText);
        Assert.Equal("✓ 沒有事等你。agent 有需要時會排到這裡最上面。", _h.Overview.NothingWaitingText);
        Assert.Null(_h.Overview.WaitingText);
        Assert.All(_h.Overview.Repositories, r => Assert.Equal("沒有事等你", r.StateText));

        _h.Put(B, new Shop("b-decide") { Questions = 1 });

        Assert.Null(_h.Overview.NothingWaitingText);
        Assert.Equal("1 件等你", _h.Overview.WaitingText);
    }

    [Fact]
    [Trait("AC", "overview.states")]
    public async Task ARepositoryThatCannotBeRead_IsNamedAsLeftOut()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("a-idle"));
        _h.Put(B);
        _h.Break(C, "sforge list timed out");

        Assert.Equal("不含讀不到的 docs", _h.Overview.Note);
        Assert.Equal("✓ 沒有事等你。agent 有需要時會排到這裡最上面。", _h.Overview.NothingWaitingText);
    }

    // A switch to a repository that was not checked yet goes through its check first.
    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20);
        }
    }
}
