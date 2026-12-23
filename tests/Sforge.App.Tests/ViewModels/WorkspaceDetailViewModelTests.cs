using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

public sealed class WorkspaceDetailViewModelTests
{
    private readonly DetailHarness _h = new();

    // ---------- detail.entry ----------

    [Fact]
    [Trait("AC", "detail.entry")]
    public void Open_NavigatesToTheDetailPage_AndAsksForFreshDetailsOnce()
    {
        _h.List(Ws("w1"), Ws("w2"));
        var page = _h.Create();

        page.Open("w1");

        Assert.Equal([typeof(WorkspaceDetailViewModel)], _h.Navigation.Requested);
        Assert.Equal("w1", page.WorkspaceId);
        Assert.Equal(["w1"], _h.Details.Refreshed);
    }

    [Fact]
    [Trait("AC", "detail.entry")]
    public void Back_ShowsTheWorkspaceList()
    {
        _h.List(Ws("w1"));
        var page = _h.Create();
        page.Open("w1");

        page.BackCommand.Execute(null);

        Assert.Equal(typeof(WorkspacesViewModel), _h.Navigation.Requested[^1]);
        Assert.Equal("‹ 工作區", page.BackText);
    }

    [Fact]
    [Trait("AC", "detail.entry")]
    public void RowOpen_HandsTheWorkspaceToTheOpener()
    {
        _h.List(Ws("w1"), Ws("w2"));
        var opener = new FakeWorkspaceOpener();
        var list = new WorkspacesViewModel(_h.Hub, new FakeWorkspaceSource(), new Localizer(AppLocale.TraditionalChinese), _h.Time, opener);
        var row = list.Groups.SelectMany(g => g.Rows).Single(r => r.Id == "w1");

        list.OpenCommand.Execute(row);

        Assert.Equal(["w1"], opener.Opened);
        Assert.Equal("開啟", list.OpenLabel);
    }

    [Fact]
    [Trait("AC", "detail.entry")]
    public void RailItem_SelectedAlready_ShowsItsPageAgain()
    {
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        using var theme = new Core.Theming.ThemeService(new FakeWindowsThemeSource(true), new NullThemeApplier());
        var main = new MainViewModel(_h.Navigation, localizer, new ChatPanelViewModel(theme, localizer));
        main.Start();
        _h.Navigation.Requested.Clear();
        _h.List(Ws("w1"));
        var page = _h.Create();
        page.Open("w1");

        main.ShowNavigationItemCommand.Execute(main.NavigationItems[0]);

        Assert.Equal(typeof(WorkspacesViewModel), _h.Navigation.Requested[^1]);
        Assert.Same(main.NavigationItems[0], main.SelectedNavigationItem);
    }

    // ---------- detail.default-tab ----------

    [Theory]
    [Trait("AC", "detail.default-tab")]
    [InlineData("spec", DetailTab.Spec)]
    [InlineData("target", DetailTab.Summary)]
    [InlineData("implement", DetailTab.Summary)]
    [InlineData("verify", DetailTab.Checks)]
    [InlineData("integrate", DetailTab.Summary)]
    [InlineData("pr", DetailTab.Summary)]
    [InlineData("close", DetailTab.Summary)]
    public void Open_PicksTheFirstTabByPhase(string phase, DetailTab expected)
    {
        _h.List(Ws("w1", phase));
        var page = _h.Create();

        page.Open("w1");

        Assert.Equal(expected, page.SelectedTab);
    }

    [Fact]
    [Trait("AC", "detail.default-tab")]
    public void HubChange_KeepsTheSelectedTab_ReopeningPicksByPhaseAgain()
    {
        _h.List(Ws("v", "verify"), Ws("o", "implement"));
        _h.Read("v", Req(steps: [Step("1", "doing")]), null);
        var page = _h.Create();
        page.Open("v");
        page.SelectTabCommand.Execute(DetailTab.Summary);

        _h.Read("v", Req(steps: [Step("1", "doing", "new note")]), null);
        Assert.Equal(DetailTab.Summary, page.SelectedTab);

        page.Open("o");
        page.Open("v");
        Assert.Equal(DetailTab.Checks, page.SelectedTab);
    }

    // ---------- detail.header ----------

    [Fact]
    [Trait("AC", "detail.header")]
    public void Header_ShowsTitleStateIdBranchAndType()
    {
        _h.List(Ws("20261208-export-csv", "implement", AgentActivity.Waiting, Now.AddMinutes(-5), "匯出 CSV", "feat", "feat/export-csv"));
        _h.Read("20261208-export-csv", Req(), Verify());
        var page = _h.Create();

        page.Open("20261208-export-csv");

        // The state is the status banner's (banner-design decision), shown once the details are read.
        Assert.Equal("匯出 CSV", page.Title);
        Assert.Equal(BannerState.Waiting, page.Banner!.State);
        Assert.Equal("等你", page.Banner.StateText);
        Assert.Equal("20261208-export-csv", page.WorkspaceId);
        Assert.Equal("feat/export-csv", page.Branch);
        Assert.Equal("feat", page.Type);
    }

    [Fact]
    [Trait("AC", "detail.header")]
    public void PhaseBar_HasSixLabelledSegments()
    {
        _h.List(Ws("w1", "implement"));
        var page = _h.Create();

        page.Open("w1");

        Assert.Equal(["spec", "target", "implement", "verify", "integrate", "pr"], page.Phases.Select(p => p.Name));
        Assert.Equal(
            [PhaseSegment.Done, PhaseSegment.Done, PhaseSegment.Current, PhaseSegment.Todo, PhaseSegment.Todo, PhaseSegment.Todo],
            page.Phases.Select(p => p.Segment));
    }

    [Fact]
    [Trait("AC", "detail.header")]
    public void ListChange_UpdatesTheState_WithoutReopening()
    {
        _h.List(Ws("w1", "implement", AgentActivity.Waiting, Now.AddMinutes(-5)));
        _h.Read("w1", Req(), Verify());
        var page = _h.Create();
        page.Open("w1");

        _h.List(Ws("w1", "implement", AgentActivity.Running, Now));

        Assert.Equal(BannerState.Running, page.Banner!.State);
        Assert.Equal("執行中", page.Banner.StateText);
    }

    [Fact]
    [Trait("AC", "detail.header")]
    public void PhaseOutsideTheSix_FillsNoSegment()
    {
        _h.List(Ws("w1", "close"));
        var page = _h.Create();

        page.Open("w1");

        Assert.All(page.Phases, p => Assert.Equal(PhaseSegment.Todo, p.Segment));
    }

    // ---------- detail.header-actions ----------

    [Fact]
    [Trait("AC", "detail.header-actions")]
    public void OpenFolder_OpensTheWorktree()
    {
        var w1 = Ws("w1");
        _h.List(w1);
        var page = _h.Create();
        page.Open("w1");

        page.OpenFolderCommand.Execute(null);

        Assert.Equal([w1.Path], _h.Folders.Opened);
        Assert.Equal("開啟資料夾", page.OpenFolderText);
    }

    [Fact]
    [Trait("AC", "detail.header-actions")]
    public void OpenTerminal_OpensATerminalInTheWorktree_WithNoCommand()
    {
        var w1 = Ws("w1");
        _h.List(w1);
        var page = _h.Create();
        page.Open("w1");

        page.OpenTerminalCommand.Execute(null);

        var opened = Assert.Single(_h.Terminal.Opened);
        Assert.Empty(opened.Commands);
        Assert.Equal(w1.Path, opened.WorkingDirectory);
        Assert.Equal("開終端機", page.OpenTerminalText);
    }

    // ---------- detail.gone ----------

    [Fact]
    [Trait("AC", "detail.gone")]
    public void WorkspaceLeavesTheList_KeepsTheLastContent_AndDisablesTheButtons()
    {
        _h.List(Ws("w1", title: "匯出 CSV"), Ws("w2"));
        _h.Read("w1", Req(goal: "G1"), Verify());
        var page = _h.Create();
        page.Open("w1");
        Assert.False(page.IsGone);
        Assert.True(page.OpenFolderCommand.CanExecute(null));

        _h.List(Ws("w2"));

        Assert.True(page.IsGone);
        Assert.Equal("這個工作區已經結束（不在 sforge list 裡）", page.GoneText);
        Assert.Equal("匯出 CSV", page.Title);
        Assert.Equal("G1", page.Goal);
        Assert.False(page.OpenFolderCommand.CanExecute(null));
        Assert.False(page.OpenTerminalCommand.CanExecute(null));
    }

    // ---------- detail.read-states ----------

    [Fact]
    [Trait("AC", "detail.read-states")]
    public void Loading_Then_Read_Then_Failed_Then_ReadAgain()
    {
        _h.List(Ws("w1"));
        var page = _h.Create();
        page.Open("w1");

        Assert.True(page.IsLoading);
        Assert.Equal(string.Empty, page.Goal);
        Assert.Empty(page.Progress);
        Assert.Null(page.ErrorText);

        _h.Read("w1", Req(goal: "G1", steps: [Step("1", "doing")]), Verify());
        Assert.False(page.IsLoading);
        Assert.Equal("G1", page.Goal);
        Assert.NotEmpty(page.Progress);

        _h.Fail("w1", "boom");
        Assert.Equal("無法讀取工作區內容：boom", page.ErrorText);
        Assert.Equal("G1", page.Goal);
        Assert.NotEmpty(page.Progress);

        _h.Read("w1", Req(goal: "G2"), Verify());
        Assert.Null(page.ErrorText);
        Assert.Equal("G2", page.Goal);
    }

    // ---------- detail.tab-badges ----------

    [Fact]
    [Trait("AC", "detail.tab-badges")]
    public void Badges_CountOpenQuestions_WaitingManualCases_AndFailures()
    {
        _h.List(Ws("w1", "verify"));
        _h.Read(
            "w1",
            Req(open: [Open("a"), Open("b")], cases: [Case("m1", "manual"), Case("m2", "manual"), Case("m3", "manual"), Case("a1"), Case("a2")]),
            Verify(
                NoResult("m1", "manual"),
                Result("m2", "PASS", "manual", "developer"),
                Result("m3", "PASS", "manual", "developer", commit: "2222222bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"),
                Result("a1", "FAIL"),
                Result("a2", "PASS")));
        var page = _h.Create();

        page.Open("w1");

        Assert.Equal("概要", page.SummaryTabText);
        Assert.Equal("規格", page.SpecTabText);
        Assert.Equal("驗收", page.ChecksTabText);
        Assert.Equal("2 待決定", page.SpecBadge);
        Assert.Equal("2 等你檢查", page.ChecksWaitingBadge);
        Assert.Equal("1 未通過", page.ChecksFailedBadge);
    }

    [Fact]
    [Trait("AC", "detail.tab-badges")]
    public void Badges_AreHidden_WhenNothingWaitsOrFailed()
    {
        _h.List(Ws("w1", "verify"));
        _h.Read("w1", Req(cases: [Case("m2", "manual"), Case("a2")]), Verify(Result("m2", "PASS", "manual", "developer"), Result("a2", "PASS")));
        var page = _h.Create();

        page.Open("w1");

        Assert.Null(page.SpecBadge);
        Assert.Null(page.ChecksWaitingBadge);
        Assert.Null(page.ChecksFailedBadge);
    }

    // ---------- detail.locale ----------

    [Fact]
    [Trait("AC", "detail.locale")]
    public void English_TabsBadgeStateAndNowCard()
    {
        _h.List(Ws("w1", "implement", AgentActivity.Waiting, Now.AddMinutes(-5)));
        _h.Read("w1", Req(open: [Open("a")]), Verify());
        var page = _h.Create(AppLocale.English);

        page.Open("w1");

        Assert.Equal(["Summary", "Spec", "Checks"], [page.SummaryTabText, page.SpecTabText, page.ChecksTabText]);
        Assert.Equal("1 open question", page.SpecBadge);
        Assert.Equal("Waiting for you", page.Banner!.StateText);
        Assert.Equal("The agent is waiting for your reply in its terminal. Go back to the terminal.", page.Banner.Text);
        Assert.Equal("Last update 5 minutes ago", page.Banner.TimeText);
    }
}
