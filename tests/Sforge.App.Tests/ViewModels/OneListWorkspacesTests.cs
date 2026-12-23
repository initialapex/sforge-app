using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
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
        Assert.Contains(_h.Overview.Workspaces, r => r.AutomationId == $"OverviewPending-app-{id}");
        var opened = await _h.Agents.OpenTaskAsync(id, "The part of tools", "tools");
        Assert.Null(opened.Error);
        Assert.Contains(_h.Overview.Workspaces, r => r.AutomationId == $"OverviewPending-app-{id}");

        _h.EndTurn(id);

        Assert.Equal([$"OverviewPending-tools-{opened.SessionId}"], _h.Overview.Workspaces.Select(r => r.AutomationId));
        Assert.Contains(_h.Chats.Rows, r => r.SessionId == id);
    }

    private static ArchivedTask Finished(string id, DateTimeOffset closed) =>
        new(id, "Finished " + id[9..], "feat", "merged", closed.AddHours(-2), closed, null, null, "feat/" + id);
}
