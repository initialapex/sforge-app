using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The mockup review stop (review-stop, review-files, banner-order, accept-note; mockup sketch-tab-v2): the lead's
/// review-stop.json asks, the 草圖 tab shows the version, the developer accepts or sketches feedback.
/// </summary>
public sealed class MockupReviewTests
{
    private const string RefV2 = ".sforge/scratch/x-v2.html";

    private readonly StopHarness _s = new();

    private FakeReviewStopStore Stops => _s.Stops;

    // mockup v1 answered with sketch 1, mockup v2 waiting.
    private void TwoVersions()
    {
        Stops.Write(Worktree, MockupStop(1, ".sforge/scratch/x-v1.html"), MockupStop(2, RefV2));
        Stops.Append(Worktree, new ReviewStopAnswer("mockup-v1", ReviewStopAnswerState.Feedback, 1, null, Now.AddMinutes(-30)));
    }

    private static MockupViewModel Chip(WorkspaceDetailViewModel page, int version) =>
        Assert.Single(page.Sketch.Mockups, m => m.Version == version);

    // ---------- mockup-review.waiting ----------

    [Fact]
    [Trait("AC", "mockup-review.waiting")]
    [Trait("AC", "stage.says-what-waits")]
    public void AWaitingMockupStop_IsTheBanner_TheSketchBadge_AndAnOrangeChip()
    {
        TwoVersions();
        _s.Workspace(Req());

        var page = _s.Page();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Waiting, banner.State);
        Assert.Equal(("需要你", "審查 mockup v2", "前往審查"), _s.H.Stage(page).Says);
        Assert.Equal("審查 v2", page.SketchBadge);
        Assert.True(Chip(page, 2).IsWaiting);
    }

    [Fact]
    [Trait("AC", "mockup-review.waiting")]
    [Trait("AC", "stage.go-targets")]
    public void ShowMockup_OpensTheSketchTab_OnTheWaitingVersion_AndFocusesAccept()
    {
        TwoVersions();
        _s.Workspace(Req());
        var page = _s.Page();
        var focused = new List<string>();
        page.Sketch.FocusRequested += (_, id) => focused.Add(id);

        _s.H.Stage(page).Go();

        Assert.Equal(DetailTab.Sketch, page.SelectedTab);
        var shown = Assert.IsType<MockupViewModel>(page.Sketch.SelectedMockup);
        Assert.Equal(2, shown.Version);
        Assert.Equal("等你審查", shown.StateText);
        Assert.True(shown.ShowsAccept);
        Assert.Equal(["MockupAccept"], focused);
    }

    [Fact]
    [Trait("AC", "mockup-review.waiting")]
    public void AnOlderVersion_OnlyOffersDrawingOnIt_NoAccept()
    {
        TwoVersions();
        _s.Workspace(Req());
        var page = _s.Page();
        page.SelectTabCommand.Execute(DetailTab.Sketch);

        var v1 = Chip(page, 1);
        page.Sketch.SelectMockupCommand.Execute(v1);

        Assert.False(v1.IsWaiting);
        Assert.False(v1.ShowsAccept);
        Assert.True(v1.ShowsFeedback);
        Assert.Equal("在這版上畫", v1.FeedbackText);
    }

    // ---------- mockup-review.banner-order ----------

    [Fact]
    [Trait("AC", "mockup-review.banner-order")]
    public void APromptOfTheAppAgent_WinsOverTheStop_TheStopShowsOnceItIsAnswered()
    {
        Stops.Write(Worktree, MockupStop(2, RefV2));
        _s.Workspace(Req());
        var page = _s.Page();
        var stage = _s.H.Stage(page);
        _s.Hub.Apply(new MessageSent(S1, "go", Now));
        _s.Hub.Apply(new PermissionRequested(InboxHub.Ask(S1, "p", "git push", PermissionRisk.Normal), Now));

        Assert.Equal(("需要你", "lead 要執行指令，等你允許", "前往處理"), stage.Says);

        _s.Hub.Apply(new PermissionResolved("p", Now));

        Assert.Equal(("需要你", "審查 mockup v2", "前往審查"), stage.Says);
    }

    [Fact]
    [Trait("AC", "mockup-review.banner-order")]
    public void TheStop_WinsOverATerminalAgentThatWaits()
    {
        Stops.Write(Worktree, MockupStop(2, RefV2));
        _s.Workspace(Req(), session: false, activity: AgentActivity.Waiting);

        var page = _s.Page();

        Assert.Equal(BannerState.Waiting, page.Banner!.State);
        Assert.Equal(("需要你", "審查 mockup v2", "前往審查"), _s.H.Stage(page).Says);
    }

    [Fact]
    [Trait("AC", "mockup-review.banner-order")]
    public void TheStop_WinsOverOpenEntries_WhichGetTheChip()
    {
        Stops.Write(Worktree, MockupStop(2, RefV2));
        _s.Workspace(Req(open: [Open("a"), Open("b")]));

        var page = _s.Page();

        Assert.Equal(("需要你", "審查 mockup v2", "前往審查"), _s.H.Stage(page).Says);
    }

    [Fact]
    [Trait("AC", "mockup-review.banner-order")]
    public void AMockupStopAndASpecFinalStop_TheMockupComesFirst()
    {
        Stops.Write(Worktree, SpecFinal(), MockupStop(2, RefV2));
        _s.Workspace(Req());

        var page = _s.Page();

        Assert.Equal(("需要你", "審查 mockup v2", "前往審查"), _s.H.Stage(page).Says);
    }

    // ---------- mockup-review.accept ----------

    [Fact]
    [Trait("AC", "mockup-review.accept")]
    public async Task Accept_RecordsAccepted_AndTellsTheAgent()
    {
        TwoVersions();
        _s.Workspace(Req());
        var page = _s.Page();
        _s.H.Stage(page).Go();
        var v2 = Assert.IsType<MockupViewModel>(page.Sketch.SelectedMockup);

        await v2.AcceptCommand.ExecuteAsync(null);

        var answer = Assert.Single(Stops.Written(Worktree), a => a.StopId == "mockup-v2");
        Assert.Equal(ReviewStopAnswerState.Accepted, answer.State);
        Assert.Equal(Now, answer.At);
        var (workspace, text) = Assert.Single(_s.Conversations.Sent);
        Assert.Equal(Id, workspace);
        Assert.Equal("[mockup v2] 開發者接受 mockup v2（.sforge/scratch/x-v2.html）", text);
    }

    [Fact]
    [Trait("AC", "mockup-review.accept")]
    public async Task AfterAccept_TheChipSaysAccepted_TheBarIsGreen_AndTheBannerDropsTheStop_TheStopsFileIsUntouched()
    {
        TwoVersions();
        _s.Workspace(Req());
        var page = _s.Page();
        _s.H.Stage(page).Go();
        var v2 = Assert.IsType<MockupViewModel>(page.Sketch.SelectedMockup);

        await v2.AcceptCommand.ExecuteAsync(null);

        var chip = Chip(page, 2);
        Assert.Contains("✓ 已接受", chip.TagText, StringComparison.Ordinal);
        Assert.True(chip.IsAccepted);
        Assert.False(chip.IsWaiting);
        Assert.DoesNotContain("審查", _s.H.Stage(page).Text, StringComparison.Ordinal);
        Assert.Null(page.SketchBadge);
        Assert.Equal(["mockup-v1", "mockup-v2"], Stops.ReadStops(Worktree).Select(s => s.Id));
    }

    // ---------- mockup-review.missing ----------

    [Fact]
    [Trait("AC", "mockup-review.missing")]
    public void AMissingMockupFile_ShowsTheMissingText_AcceptAndFeedbackAreDisabled()
    {
        Stops.Write(Worktree, MockupStop(2, RefV2));
        Stops.MissingRefs.Add(RefV2);
        _s.Workspace(Req());
        var page = _s.Page();
        page.SelectTabCommand.Execute(DetailTab.Sketch);

        var v2 = Chip(page, 2);
        page.Sketch.SelectMockupCommand.Execute(v2);

        Assert.Contains("找不到 mockup 檔案", v2.MissingText, StringComparison.Ordinal);
        Assert.False(v2.AcceptCommand.CanExecute(null));
        Assert.False(v2.FeedbackCommand.CanExecute(null));
    }
}
