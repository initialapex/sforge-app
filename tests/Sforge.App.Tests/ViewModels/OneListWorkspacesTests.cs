using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The workspaces page: a section per repository in a group, the three state groups without one.</summary>
public sealed class OneListWorkspacesTests : IDisposable
{
    private readonly OneListHarness _h = new();

    public void Dispose() => _h.Dispose();

    private WorkspaceRepositoryViewModel Section(string key) => SectionOf(_h, key);

    private static WorkspaceRepositoryViewModel SectionOf(OneListHarness h, string key) => Assert.Single(h.Workspaces.Repositories, s => s.Key == key);

    private WorkspaceRowViewModel Row(string section, string id) => Assert.Single(Section(section).Groups.SelectMany(g => g.Rows), r => r.Id == id);

    [Fact]
    [Trait("AC", "workspaces.repo-sections")]
    public async Task AGroup_ShowsEveryRepositoryInItsOrder_AndSaysWhyOneIsEmpty()
    {
        _h.Files.Directories.Remove(C);
        await _h.OpenGroupAsync();
        _h.Put(
            A,
            new Shop("a-idle1"), new Shop("a-idle2"), new Shop("a-idle3"), new Shop("a-idle4"),
            new Shop("a-run") { Activity = AgentActivity.Running, At = Now },
            new Shop("a-merged", "pr") { Merged = true },
            new Shop("a-decide") { Questions = 1 });
        _h.Put(B);
        _h.Break(C, "not found");

        Assert.Equal(["WorkspaceRepo-app", "WorkspaceRepo-tools", "WorkspaceRepo-docs"], _h.Workspaces.Repositories.Select(s => s.AutomationId));
        var work = Section("app");
        Assert.Equal(["waiting", "running", "idle"], work.Groups.Select(g => g.Key));
        Assert.Equal(["a-decide", "a-merged"], work.Groups[0].Rows.Select(r => r.Id));
        Assert.All(["2 等你", "1 執行中", "4 閒置"], text => Assert.Contains(text, work.StateText, StringComparison.Ordinal));
        Assert.Equal("app-a-decide", work.Groups[0].Rows[0].Key);
        Assert.Equal((2, "再顯示 2 個閒置"), (work.Groups[2].Rows.Count, work.MoreText));
        Assert.Equal(("沒有進行中的工作", 0), (Section("tools").MessageText, Section("tools").Groups.Count));
        Assert.Equal(("讀不到：找不到資料夾", "編輯專案組 ›"), (Section("docs").MessageText, Section("docs").FixText));

        _h.Workspaces.ShowIdleCommand.Execute(work);

        Assert.Equal((4, null), (Section("app").Groups[2].Rows.Count, Section("app").MoreText));
    }

    [Fact]
    [Trait("AC", "workspaces.repo-sections")]
    public async Task ACollapsedSection_StaysCollapsedAfterARestart_AndStillSaysWhatWaits()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("a-decide") { Questions = 1 });
        _h.Put(B, new Shop("b-decide") { Questions = 1 });
        _h.Put(C);
        Assert.Equal("全部收合", _h.Workspaces.ToggleAllText);

        _h.Workspaces.ToggleRepositoryCommand.Execute(Section("tools"));

        Assert.True(Section("tools").IsCollapsed);

        using var next = new OneListHarness(_h.Files);
        await next.OpenGroupAsync();
        next.Put(A, new Shop("a-decide") { Questions = 1 });
        next.Put(B, new Shop("b-decide") { Questions = 1 });
        next.Put(C);

        Assert.Equal((false, true), (SectionOf(next, "app").IsCollapsed, SectionOf(next, "tools").IsCollapsed));
        Assert.Contains("1 等你", SectionOf(next, "tools").StateText, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "workspaces.repo-sections")]
    public async Task CloseAndRestart_WorkOnTheRowsRepository_WhenTwoHaveTheSameId()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("same", "pr") { Merged = true });
        _h.Put(B, new Shop("same", "pr") { Merged = true }, new Shop("stopped"));
        _h.Put(C);
        var failed = _h.Agent(B, "stopped");
        _h.Fail(failed);

        await _h.Workspaces.RestartCommand.ExecuteAsync(Row("tools", "stopped"));
        Assert.Equal([failed], _h.Sessions.Restarts);

        _h.Workspaces.CloseCommand.Execute(Row("tools", "same"));
        Assert.Equal((true, false), (Row("tools", "same").IsConfirmingClose, Row("app", "same").IsConfirmingClose));
        Assert.Empty(_h.Closer.Closed);
        await _h.Workspaces.ConfirmCloseCommand.ExecuteAsync(Row("tools", "same"));

        Assert.Equal([(B, "same")], _h.Closer.Closed);
        Assert.Equal(["stopped"], Section("tools").Groups.SelectMany(g => g.Rows).Select(r => r.Id));
        Assert.Equal(["same"], Section("app").Groups.SelectMany(g => g.Rows).Select(r => r.Id));
        Assert.Equal(A, _h.Window.RepositoryPath);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("AC", "workspaces.repo-sections")]
    public async Task OpenAndChat_OfAnotherRepository_ShowItsWorkspace(bool chat)
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("same"));
        _h.Put(B, new Shop("same"));
        _h.Put(C);
        _h.Shell.Show("NavWorkspaces");

        (chat ? _h.Workspaces.ChatCommand : _h.Workspaces.OpenCommand).Execute(Row("tools", "same"));
        for (var i = 0; i < 100 && (chat ? _h.Panel.Shown.Count == 0 : _h.Shell.CurrentViewModel is not WorkspaceDetailViewModel); i++)
        {
            await Task.Delay(20);
        }

        Assert.Equal(B, _h.Window.RepositoryPath);
        if (chat)
        {
            Assert.Equal("same", Assert.Single(_h.Panel.Shown).WorkspaceId);
        }
        else
        {
            Assert.Same(_h.Detail, _h.Shell.CurrentViewModel);
            Assert.Equal("same", _h.Detail.WorkspaceId);
        }
    }

    [Fact]
    [Trait("AC", "workspaces.single-repo")]
    public async Task ASingleRepository_KeepsTheThreeGroups_WithAMergedWorkspaceLastInWaiting()
    {
        await _h.OpenSingleAsync();
        _h.Put(
            A,
            new Shop("merged", "pr") { Merged = true },
            new Shop("idle"),
            new Shop("run") { Activity = AgentActivity.Running, At = Now },
            new Shop("decide") { Questions = 1 });

        Assert.Empty(_h.Workspaces.Repositories);
        Assert.Empty(_h.Workspaces.NewTaskRepositories);
        Assert.Equal(["WorkspaceGroup-waiting", "WorkspaceGroup-running", "WorkspaceGroup-idle"], _h.Workspaces.Groups.Select(g => g.AutomationId));
        Assert.Equal(["decide", "merged"], _h.Workspaces.Groups[0].Rows.Select(r => r.Key));
        var merged = _h.Workspaces.Groups[0].Rows[1];
        Assert.Equal((true, "分支已合併進 develop，可以收尾"), (merged.CanClose, merged.ReasonText));

        _h.Workspaces.CloseCommand.Execute(merged);
        await _h.Workspaces.ConfirmCloseCommand.ExecuteAsync(_h.Workspaces.Groups[0].Rows[1]);

        Assert.Equal("merged", Assert.Single(_h.Closer.Closed).WorkspaceId);
        Assert.Equal(["decide"], _h.Workspaces.Groups[0].Rows.Select(r => r.Id));
    }

    [Fact]
    [Trait("AC", "workspaces.single-repo")]
    public async Task ASingleRepository_SaysWhenNothingWaits()
    {
        await _h.OpenSingleAsync();
        _h.Put(A, new Shop("idle"));

        Assert.Equal("✓ 沒有事等你。agent 有需要時會排到這裡最上面。", _h.Workspaces.NothingWaitingText);

        _h.Put(A, new Shop("idle"), new Shop("decide") { Questions = 1 });

        Assert.Null(_h.Workspaces.NothingWaitingText);
    }

    [Fact]
    [Trait("AC", "workspaces.finished-group")]
    public async Task TheFinishedWorkspacesOfTheGroup_AreOneListByDate_AndOpenInTheirRepository()
    {
        _h.Archives.Tasks[A] = [Finished("20261220-one", Now.AddHours(-3)), Finished("20261219-two", Now.AddDays(-1))];
        _h.Archives.Tasks[B] = [Finished("20261220-three", Now.AddHours(-1)), Finished("20261219-four", Now.AddDays(-1).AddHours(1))];
        _h.Archives.Errors[C] = "sforge archive timed out";
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Break(C, "sforge list timed out");
        _h.Shell.Show("NavWorkspaces");

        _h.Workspaces.ShowFinished = true;

        Assert.Equal(["today", "yesterday"], _h.Workspaces.FinishedGroups.Select(g => g.Key));
        Assert.Equal(
            [("tools-20261220-three", "tools"), ("app-20261220-one", "app"), ("tools-20261219-four", "tools"), ("app-20261219-two", "app")],
            _h.Workspaces.FinishedGroups.SelectMany(g => g.Rows).Select(r => (r.Key, r.RepositoryText)));
        Assert.Equal("無法讀取 docs 已結束的工作區：sforge archive timed out", _h.Workspaces.ErrorText);

        _h.Workspaces.SearchText = "tools";
        Assert.Equal(["20261220-three", "20261219-four"], _h.Workspaces.FinishedGroups.SelectMany(g => g.Rows).Select(r => r.Id));

        _h.Workspaces.OpenFinishedCommand.Execute(_h.Workspaces.FinishedGroups[0].Rows[0]);
        for (var i = 0; i < 100 && _h.Detail.Goal != "Goal of " + B; i++)
        {
            await Task.Delay(20);
        }

        Assert.Same(_h.Detail, _h.Shell.CurrentViewModel);
        Assert.Equal((true, "20261220-three", "tools", "Goal of " + B), (_h.Detail.IsFinished, _h.Detail.WorkspaceId, _h.Detail.RepositoryText, _h.Detail.Goal));
    }

    [Fact]
    [Trait("AC", "new-task.repo-choice")]
    public async Task ANewTask_StartsInTheChosenRepository_AndTheAppStaysWhereItIs()
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Put(C);
        Assert.Equal(["app", "tools", "docs"], _h.Workspaces.NewTaskRepositories.Select(r => r.Key));
        Assert.Equal(A, _h.Workspaces.NewTaskRepository?.Path);

        _h.Workspaces.NewTaskRepository = _h.Workspaces.NewTaskRepositories[1];
        _h.Workspaces.NewTaskText = "Add an option";
        await _h.Workspaces.StartNewTaskCommand.ExecuteAsync(null);

        Assert.Equal(B, Assert.Single(_h.Claudes).Spec.WorkingDirectory);
        Assert.Equal("Add an option", Assert.Single(Section("tools").Groups.SelectMany(g => g.PendingRows)).Title);
        Assert.Empty(Section("app").Groups.SelectMany(g => g.PendingRows));
        Assert.Equal((A, A), (_h.Window.RepositoryPath, _h.Hub.State.RepositoryPath));
        Assert.Equal(string.Empty, _h.Workspaces.NewTaskText);
        Assert.Equal(A, _h.Workspaces.NewTaskRepository?.Path);
        Assert.Empty(_h.Panel.ShownSessions);
    }

    [Fact]
    [Trait("AC", "new-task.repo-choice")]
    public async Task ANewTaskThatDoesNotStart_KeepsTheText()
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Put(C);
        _h.StartError = new InvalidOperationException("claude was not found");
        Assert.Equal(3, _h.Workspaces.NewTaskRepositories.Count);
        _h.Workspaces.NewTaskRepository = _h.Workspaces.NewTaskRepositories[1];
        _h.Workspaces.NewTaskText = "Add an option";

        await _h.Workspaces.StartNewTaskCommand.ExecuteAsync(null);

        Assert.Equal(B, Assert.Single(_h.Claudes).Spec.WorkingDirectory);
        Assert.Equal("Add an option", _h.Workspaces.NewTaskText);
    }

    [Fact]
    [Trait("AC", "new-task.dispatched")]
    public async Task ADispatchedNewTask_LeavesTheListWhenItsTurnEnds_AndItsChatStays()
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Put(C);
        var id = Assert.NotNull(await _h.Agents.StartNewTaskAsync("Change both repositories"));
        Assert.Contains(Section("app").Groups.SelectMany(g => g.PendingRows), r => r.SessionId == id);
        var opened = await _h.Agents.OpenTaskAsync(id, "The part of tools", "tools");
        Assert.Null(opened.Error);
        Assert.Contains(Section("app").Groups.SelectMany(g => g.PendingRows), r => r.SessionId == id);

        _h.EndTurn(id);

        Assert.Equal(opened.SessionId, Assert.Single(_h.Workspaces.PendingRows()).SessionId);
        Assert.Equal(opened.SessionId, Assert.Single(Section("tools").Groups.SelectMany(g => g.PendingRows)).SessionId);
        Assert.Contains(_h.Chats.Rows, r => r.SessionId == id);
    }

    [Fact]
    [Trait("AC", "overview.one-row")]
    public async Task AWorkspaceWithTwoMatters_IsOneRow_WithTheMostUrgentReason_AndTheRestBehindIt()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("a-run") { Activity = AgentActivity.Running, At = Now }, new Shop("a-idle"));
        _h.Put(B, new Shop("b-both") { Questions = 2 });
        _h.Put(C);
        _h.AskPermission(_h.Agent(B, "b-both"), "git push");

        Assert.Equal(["app-a-run", "app-a-idle", "tools-b-both"], _h.Workspaces.Rows().Select(r => r.Key));
        var both = Row("tools", "b-both");
        Assert.True(both.IsWaiting);
        Assert.Equal(("等你允許：Bash · git push", "另有 2 待決定"), (both.ReasonText, both.OtherText));
        Assert.All(_h.Workspaces.Rows().Take(2), r => Assert.Equal((false, null, null), (r.IsWaiting, r.ReasonText, r.OtherText)));
    }

    [Fact]
    [Trait("AC", "overview.order")]
    public async Task TheRowsAreInTheOrderOfUrgency_AndMoreCountsOnlyIdleOnes()
    {
        await _h.OpenGroupAsync();
        _h.Put(
            A,
            [
                new Shop("merged", "pr") { Merged = true },
                new Shop("manual", "verify") { ManualCases = 3 },
                .. Enumerable.Range(1, 6).Select(i => new Shop("idle" + i)),
                .. Enumerable.Range(1, 5).Select(i => new Shop("run" + i) { Activity = AgentActivity.Running, At = Now }),
                new Shop("decide") { Questions = 1 },
                new Shop("stopped"),
            ]);
        _h.Put(B);
        _h.Put(C);
        _h.Fail(_h.Agent(A, "stopped"));

        var rows = _h.Workspaces.Rows();
        Assert.Equal(
            [("stopped", "執行失敗（exit code 1）"), ("decide", null), ("manual", "還有 3 個 case 要你手動檢查"), ("merged", "分支已合併進 develop，可以收尾")],
            rows.TakeWhile(r => r.IsWaiting).Select(r => (r.Id, r.Id == "decide" ? null : r.ReasonText)));
        Assert.Equal([.. Enumerable.Repeat("running", 5), "idle", "idle"], rows.Skip(4).Select(r => r.StateKey));
        Assert.Equal("再顯示 4 個閒置", Section("app").MoreText);

        _h.Workspaces.ShowIdleCommand.Execute(Section("app"));

        Assert.Equal((15, null), (_h.Workspaces.Rows().Count, Section("app").MoreText));
    }

    [Fact]
    [Trait("AC", "overview.order")]
    public async Task ManyWaitingRows_AreAllShown()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, [.. Enumerable.Range(1, 10).Select(i => new Shop("wait" + i) { Questions = 1 }), .. Enumerable.Range(1, 9).Select(i => new Shop("idle" + i))]);
        _h.Put(B);
        _h.Put(C);

        Assert.Equal((10, 12), (_h.Workspaces.Rows().Count(r => r.IsWaiting), _h.Workspaces.Rows().Count));
        Assert.Equal("再顯示 7 個閒置", Section("app").MoreText);
    }

    [Fact]
    [Trait("AC", "overview.chat-row")]
    public async Task ChatsThatWait_AreInTheCount_AndANewTaskThatAnswered_HasARowThatDoesNotWait()
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Put(C);
        _h.AskPermission(_h.Chat(B, "Can the clock run at 1 MHz?"), "idf.py monitor");
        _h.Fail(_h.Chat(B, "Explain the build"));
        _h.EndTurn(_h.Chat(B, "Nothing to answer here"));
        var task = _h.Chat(B, "Add an option", newTask: true);
        _h.EndTurn(task);

        Assert.Equal(2, _h.Rail("NavWorkspaces").Count);
        var pending = Assert.Single(Section("tools").Groups.SelectMany(g => g.PendingRows));
        Assert.Equal((task, "Add an option", false), (pending.SessionId, pending.Title, pending.IsWaiting));
    }

    [Fact]
    [Trait("AC", "overview.row-actions")]
    public async Task Close_AsksInTheRow_AndRunsInTheRowsRepository()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("same"));
        _h.Put(B, new Shop("same", "pr") { Merged = true });
        _h.Put(C);
        WorkspaceRowViewModel Same() => Row("tools", "same");
        Assert.True(Same().CanClose);
        Assert.False(Row("app", "same").CanClose);

        _h.Workspaces.CloseCommand.Execute(Same());
        Assert.True(Same().IsConfirmingClose);
        Assert.Empty(_h.Closer.Closed);

        _h.Workspaces.CancelCloseCommand.Execute(Same());
        Assert.False(Same().IsConfirmingClose);
        Assert.Empty(_h.Closer.Closed);

        _h.Closer.Error = "the worktree is in use";
        _h.Workspaces.CloseCommand.Execute(Same());
        await _h.Workspaces.ConfirmCloseCommand.ExecuteAsync(Same());
        Assert.Equal("無法收尾：the worktree is in use", Same().CloseError);

        _h.Closer.Error = null;
        _h.Workspaces.CloseCommand.Execute(Same());
        await _h.Workspaces.ConfirmCloseCommand.ExecuteAsync(Same());

        Assert.Equal([(B, "same"), (B, "same")], _h.Closer.Closed);
        Assert.Equal(["app-same"], _h.Workspaces.Rows().Select(r => r.Key));
        Assert.Equal(A, _h.Window.RepositoryPath);
    }

    [Fact]
    [Trait("AC", "overview.row-actions")]
    public async Task RestartAndDismiss_WorkOnTheRowsAgent_WithoutASwitch()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("same"));
        _h.Put(B, new Shop("same"));
        _h.Put(C);
        var own = _h.Agent(A, "same");
        _h.EndTurn(own);
        var failed = _h.Agent(B, "same");
        _h.Fail(failed);
        WorkspaceRowViewModel Same() => Row("tools", "same");
        Assert.Equal((true, true), (Same().CanRestart, Same().CanDismiss));

        _h.Sessions.RestartError = "claude was not found";
        await _h.Workspaces.RestartCommand.ExecuteAsync(Same());
        Assert.Equal([failed], _h.Sessions.Restarts);
        Assert.Equal("無法重新啟動 agent：claude was not found", Same().RestartError);

        _h.Workspaces.DismissCommand.Execute(Same());

        Assert.False(Same().IsWaiting);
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

        var row = Row("tools", "w");
        Assert.True(row.IsWaiting);

        _h.Workspaces.OpenCommand.Execute(row);

        await Until(() => ReferenceEquals(_h.Shell.CurrentViewModel, _h.Detail));
        Assert.Equal(B, _h.Window.RepositoryPath);
        Assert.Equal(("w", expected), (_h.Detail.WorkspaceId, _h.Detail.SelectedTab));
    }

    [Fact]
    [Trait("AC", "overview.states")]
    public async Task WhileReading_ASectionSaysSo_AndThenWhatWaits()
    {
        await _h.OpenGroupAsync();
        Assert.Equal("正在更新…", _h.Workspaces.RefreshText);
        Assert.All(_h.Workspaces.Repositories, r => Assert.Equal((true, "讀取中…"), (r.IsReading, r.MessageText)));

        _h.Put(A, new Shop("a-idle"));
        _h.Put(B, new Shop("b-decide") { Questions = 1 });
        _h.Put(C);

        Assert.All(_h.Workspaces.Repositories, r => Assert.False(r.IsReading));
        Assert.Equal([null, "1 等你", null], _h.Workspaces.Repositories.Select(r => r.WaitingText));
    }

    [Fact]
    [Trait("AC", "overview.states")]
    public async Task ARepositoryThatCannotBeRead_SaysWhyInItsSection()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("a-idle"));
        _h.Put(B);
        _h.Break(C, "sforge list timed out");

        Assert.Equal((true, "讀不到：sforge list timed out"), (Section("docs").IsUnreadable, Section("docs").MessageText));
        Assert.Equal([false, false, true], _h.Workspaces.Repositories.Select(r => r.IsUnreadable));
    }

    [Fact]
    [Trait("AC", "overview.waiting")]
    public async Task AListWithoutItsWorkspacesRead_IsNotYetNothingToDo()
    {
        await _h.OpenSingleAsync();
        _h.Hub.Apply(new WorkspacesListed([GroupHarness.Ws(A, "a1")], Now));
        Assert.Single(_h.Workspaces.Rows());
        Assert.Null(_h.Workspaces.NothingWaitingText);

        _h.Put(A, new Shop("a1") { Questions = 1 });
        Assert.Null(_h.Workspaces.NothingWaitingText);

        _h.Put(A, new Shop("a1"));
        Assert.NotNull(_h.Workspaces.NothingWaitingText);
    }

    // A switch to a repository that was not checked yet goes through its check first.
    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20);
        }
    }

    private static ArchivedTask Finished(string id, DateTimeOffset closed) =>
        new(id, "Finished " + id[9..], "feat", "merged", closed.AddHours(-2), closed, null, null, "feat/" + id);
}
