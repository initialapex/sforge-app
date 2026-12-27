using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

public sealed class WorkspacesViewModelTests
{
    private const string Repo = @"C:\work\repo";
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.FromHours(8));

    private static readonly PhaseSegment[] TargetSegments =
        [PhaseSegment.Done, PhaseSegment.Current, PhaseSegment.Todo, PhaseSegment.Todo, PhaseSegment.Todo, PhaseSegment.Todo];

    private static readonly PhaseSegment[] NoSegment = [.. Enumerable.Repeat(PhaseSegment.Todo, 6)];

    private readonly FakeTimeProvider _time = new(Now);
    private readonly ForgeHub _hub = new(null);
    private readonly FakeWorkspaceSource _source = new();

    private static WorkspaceInfo W1 => Ws("20261208-w1", "target", AgentActivity.Waiting, Now.AddMinutes(-5));

    private static WorkspaceInfo W2 => Ws("20261209-w2", "implement", AgentActivity.Running, Now.AddSeconds(-30));

    private static WorkspaceInfo W3 => Ws("20261209-w3", "spec", AgentActivity.Idle, null);

    private static WorkspaceInfo W4 => Ws("20261210-w4", "close", AgentActivity.Idle, null);

    private static WorkspaceInfo Ws(string id, string phase, AgentActivity activity, DateTimeOffset? updated) =>
        new(id, "Title " + id, "feat", phase, "feat/" + id, Repo + @"\.claude\worktrees\" + id, activity, updated);

    private WorkspacesViewModel Create(AppLocale locale = AppLocale.TraditionalChinese) =>
        new(_hub, _source, new Localizer(locale), _time);

    private void List(params WorkspaceInfo[] workspaces)
    {
        if (_hub.State.RepositoryPath is null)
        {
            _hub.Apply(new RepositoryOpened(Repo, _time.GetUtcNow()));
        }

        _hub.Apply(new WorkspacesListed(workspaces, _time.GetUtcNow()));
    }

    private static WorkspaceRowViewModel Row(WorkspacesViewModel page, string id) =>
        page.Groups.SelectMany(g => g.Rows).Single(r => r.Id == id);

    [Fact]
    [Trait("AC", "workspaces.rows")]
    public void Groups_WaitingRunningIdle_WithCounts_InTheCliOrder()
    {
        List(W1, W2, W3, W4);

        var page = Create();

        Assert.Equal("工作區", page.Title);
        Assert.Equal(4, page.Count);
        Assert.Equal(["waiting", "running", "idle"], page.Groups.Select(g => g.Key));
        Assert.Equal(["等你", "執行中", "閒置"], page.Groups.Select(g => g.Title));
        Assert.Equal([1, 1, 2], page.Groups.Select(g => g.Count));
        Assert.Equal(["WorkspaceGroup-waiting", "WorkspaceGroup-running", "WorkspaceGroup-idle"], page.Groups.Select(g => g.AutomationId));
        Assert.Equal([[W1.Id], [W2.Id], [W3.Id, W4.Id]], page.Groups.Select(g => g.Rows.Select(r => r.Id).ToArray()));
    }

    [Fact]
    [Trait("AC", "workspaces.rows")]
    public void Row_ShowsPhaseStateTimeAndTheTerminalMark()
    {
        List(W1, W2, W3, W4);

        var page = Create();

        var w1 = Row(page, W1.Id);
        Assert.Equal(W1.Title, w1.Title);
        Assert.Equal("feat", w1.Type);
        Assert.Equal("鎖定測試 2/6", w1.PhaseText);
        Assert.Equal(TargetSegments, WorkspacesViewModel.Segments(W1.Phase));
        Assert.Equal("waiting", w1.StateKey);
        Assert.Equal("等你", w1.StateText);
        Assert.Equal("已等 5 分鐘", w1.TimeText);
        Assert.True(w1.ShowTerminal);
        Assert.Equal("終端機", w1.TerminalText);

        var w2 = Row(page, W2.Id);
        Assert.Equal("最後更新 剛剛", w2.TimeText);
        Assert.Equal("執行中", w2.StateText);

        var w3 = Row(page, W3.Id);
        Assert.False(w3.ShowTerminal);
        Assert.Null(w3.TimeText);
        Assert.Equal("規格 1/6", w3.PhaseText);
        Assert.Equal("閒置", w3.StateText);

        var w4 = Row(page, W4.Id);
        Assert.Equal("close", w4.PhaseText);
        Assert.Equal(NoSegment, WorkspacesViewModel.Segments(W4.Phase));
    }

    [Fact]
    [Trait("AC", "workspaces.rows")]
    public void English_GroupTitlesAndTimes()
    {
        List(W1, W2, W3, W4);

        var page = Create(AppLocale.English);

        Assert.Equal("Workspaces", page.Title);
        Assert.Equal(["Waiting for you", "Running", "Idle"], page.Groups.Select(g => g.Title));
        Assert.Equal("waiting 5 min", Row(page, W1.Id).TimeText);
        Assert.Equal("Terminal", Row(page, W1.Id).TerminalText);
    }

    [Fact]
    [Trait("AC", "workspaces.rows")]
    public void HubChange_MovesTheRow_OnTheSamePage()
    {
        List(W1, W2, W3, W4);
        var page = Create();

        List(W1, W2 with { Activity = AgentActivity.Idle }, W3, W4);

        Assert.Equal(["waiting", "idle"], page.Groups.Select(g => g.Key));
        Assert.Equal([W2.Id, W3.Id, W4.Id], page.Groups[1].Rows.Select(r => r.Id));
        Assert.Equal(4, page.Count);
    }

    [Fact]
    [Trait("AC", "workspaces.page-states")]
    public void Opened_NotLoaded_ShowsLoading()
    {
        var page = Create();

        _hub.Apply(new RepositoryOpened(Repo, Now));

        Assert.True(page.IsLoading);
        Assert.Equal("正在讀取工作區…", page.LoadingText);
        Assert.False(page.IsEmpty);
        Assert.Empty(page.Groups);
    }

    [Fact]
    [Trait("AC", "workspaces.page-states")]
    public void LoadedWithoutWorkspaces_ShowsTheEmptyText()
    {
        var page = Create();

        List();

        Assert.False(page.IsLoading);
        Assert.True(page.IsEmpty);
        Assert.Equal("這個 repo 沒有還沒結束的工作區。", page.EmptyText);
        Assert.Equal("按左邊的「新工作」，用一句話說要做什麼。（Ctrl+0）", page.NoneText);
        Assert.Equal(0, page.Count);
    }

    [Fact]
    [Trait("AC", "workspaces.page-states")]
    public void FailedList_ShowsTheError_AndKeepsTheRows()
    {
        var page = Create();
        List(W1);
        Assert.Null(page.ErrorText);

        _hub.Apply(new ListFailed("boom", Now));

        Assert.Equal("無法讀取工作區：boom", page.ErrorText);
        Assert.Equal([W1.Id], page.Groups.SelectMany(g => g.Rows).Select(r => r.Id));
        Assert.False(page.IsEmpty);
    }

    [Fact]
    [Trait("AC", "workspaces.page-states")]
    public void RefreshText_JustNow_Updating_ThenMinutesAgo()
    {
        var page = Create();
        List(W1);
        Assert.Equal("剛剛更新", page.RefreshText);

        _time.Advance(TimeSpan.FromMinutes(3));
        _hub.Apply(new ListStarted(_time.GetUtcNow()));
        Assert.Equal("正在更新…", page.RefreshText);

        _hub.Apply(new ListFailed("x", _time.GetUtcNow()));
        Assert.Equal("3 分鐘前更新", page.RefreshText);
    }

    [Fact]
    [Trait("AC", "workspaces.page-states")]
    public async Task RefreshCommand_AsksTheSource()
    {
        var page = Create();

        await page.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(1, _source.Refreshes);
        Assert.Equal("重新整理", page.RefreshLabel);
    }
}
