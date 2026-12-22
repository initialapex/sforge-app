using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// What waits for the developer reads the same in the workspace list, the overview, the inbox and the detail page
/// (waiting-scope, stop-in-inbox, stop-reason-place, overview-other-reasons decisions).
/// </summary>
public sealed class ReviewStopPlacesTests
{
    private const string A = GroupHarness.A;
    private const string B = GroupHarness.B;
    private static readonly DateTimeOffset Now = GroupHarness.Now;
    private static readonly Guid Lead = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly ReviewStop Final = new("spec-final", ReviewStopKind.SpecFinal, null, null, 1, Now.AddMinutes(-2));
    private static readonly ReviewStop Mid = new("spec-mid", ReviewStopKind.SpecMid, null, null, 1, Now.AddMinutes(-2));
    private static readonly ReviewStop Mockup = new("mockup-v2", ReviewStopKind.Mockup, 2, ".sforge/scratch/x-v2.html", null, Now.AddMinutes(-3));

    // ---------- workspaces.review-stop ----------

    [Fact]
    [Trait("AC", "workspaces.review-stop")]
    public void AWaitingSpecStop_IsInWaiting_WithItsBadge_UntilItIsAnswered()
    {
        using var places = new Places();
        places.Show(stops: [Final]);

        Assert.Equal(["waiting"], places.List.Groups.Select(g => g.Key));
        Assert.Equal(["審查規格"], places.Row.Badges.Select(b => b.Text));
        Assert.Equal("等你", places.Row.StateText);

        places.Show(stops: [Final], answers: [new ReviewStopAnswer("spec-final", ReviewStopAnswerState.Approved, null, 1, Now)]);

        Assert.Equal(["idle"], places.List.Groups.Select(g => g.Key));
        Assert.Empty(places.Row.Badges);
    }

    [Fact]
    [Trait("AC", "workspaces.review-stop")]
    public void TheBadge_NamesTheMockupVersion_OrHowManyItemsToConfirm()
    {
        using var places = new Places();
        places.Show(stops: [Mockup]);
        Assert.Equal(["審查 mockup v2"], places.Row.Badges.Select(b => b.Text));

        var needed = DetailHarness.Req(
            decisions: [StopHarness.NeededDecision("a", "A")],
            cases: [StopHarness.NeededCase("x.one"), StopHarness.NeededCase("x.two"), DetailHarness.Case("x.three")]);
        places.Show(req: needed, stops: [Mid]);
        Assert.Equal(["確認 3 項"], places.Row.Badges.Select(b => b.Text));
    }

    // ---------- workspaces.same-rule ----------

    [Fact]
    [Trait("AC", "workspaces.same-rule")]
    public void TheList_TheOverview_AndTheBanner_SayTheSame()
    {
        var open = DetailHarness.Req(open: [DetailHarness.Open("q")]);
        var manual = DetailHarness.Req(cases: [DetailHarness.Case("a.look", "manual")]);
        var unchecked1 = DetailHarness.Verify(DetailHarness.NoResult("a.look", "manual"));
        Situation[] situations =
        [
            new("permission before a stop", p => { p.Show(stops: [Final]); p.OpenLead(); p.Ask(); }, "waiting", "等你允許：Bash · dotnet build", BannerState.Waiting),
            new("failed before a stop", p => { p.Show(stops: [Final]); p.OpenLead(); p.FailLead(); }, "failed", "執行失敗（exit code 1）", BannerState.Failed),
            new("mockup before spec", p => p.Show(stops: [Final, Mockup]), "waiting", "等你審查 mockup v2", BannerState.Waiting),
            new("stop while running", p => p.Show(AgentActivity.Running, stops: [Final]), "waiting", "等你審查規格，準備定稿", BannerState.Waiting),
            new("terminal waits", p => p.Show(AgentActivity.Waiting), "waiting", "agent 在終端機等你", BannerState.Waiting),
            new("question while running", p => p.Show(AgentActivity.Running, req: open), "waiting", "1 題等你決定", BannerState.Waiting),
            new("manual case in verify", p => p.Show(phase: "verify", req: manual, verify: unchecked1), "waiting", "還有 1 個 case 要你手動檢查", BannerState.Waiting),
            new("running", p => p.Show(AgentActivity.Running), "running", null, BannerState.Running),
            new("idle", p => p.Show(), "idle", null, BannerState.Idle),
            new("merged", p => { p.Show(phase: "pr"); p.Merge(); }, "close", "分支已合併進 基礎分支，可以收尾", BannerState.Finished),
        ];

        // In the list a merged workspace is in 等你 while its row still says what its agent does.
        var expected = situations.Select(s => (s.Name, List: s.Key == "close" ? "idle" : s.Key, Overview: s.Key, s.Reason, s.Banner));
        var actual = situations.Select(s =>
        {
            using var places = new Places();
            s.Arrange(places);
            var overview = Assert.Single(places.H.Overview.Workspaces);
            return (s.Name, List: places.Row.StateKey, Overview: overview.StateKey, overview.ReasonText, places.Page.Banner!.State);
        }).ToList();

        Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second));
    }

    // ---------- overview.review-stop ----------

    [Fact]
    [Trait("AC", "overview.review-stop")]
    public void AStopOfTheCurrentRepository_IsInTheOverview()
    {
        using var places = new Places();
        places.Show(stops: [Final]);

        AssertOverviewWaits(places.H.Overview, A, "a");

        places.Show(req: DetailHarness.Req(open: [DetailHarness.Open("q1"), DetailHarness.Open("q2")]));
        Assert.Equal("2 題等你決定", Assert.Single(places.H.Overview.Workspaces).ReasonText);
    }

    [Fact]
    [Trait("AC", "overview.review-stop")]
    public void AStopOfAnotherRepository_IsInTheOverview()
    {
        using var places = new Places();
        places.H.Read(B, [GroupHarness.Ws(B, "w1", "spec")], [GroupHarness.Asks("w1", 0) with { Stops = [Final] }]);

        AssertOverviewWaits(places.H.Overview, B, "b");
    }

    private static void AssertOverviewWaits(OverviewViewModel overview, string repository, string key)
    {
        var row = Assert.Single(overview.Workspaces);
        Assert.Equal((key, "waiting", "等你", "等你審查規格，準備定稿"), (row.Repository, row.StateKey, row.StateText, row.ReasonText));
        Assert.Equal("1 件等你", overview.Repositories.Single(r => r.Path == repository).StateText);
    }

    // ---------- inbox.review-stop ----------

    [Fact]
    [Trait("AC", "inbox.review-stop")]
    public void TheInboxItem_SaysWhatToReview_OpensIt_AndGoesWithTheAnswer()
    {
        using var places = new Places();
        places.Show(AgentActivity.Waiting, stops: [Mockup, Final]);
        var opened = new List<(string, ReviewStopKind)>();
        var inbox = places.Inbox(new Opener(opened));

        var section = Assert.Single(inbox.Sections);
        Assert.Equal(("stops", 2), (section.Key, section.Count));
        var items = section.Items.Cast<ReviewStopItemViewModel>().ToList();
        Assert.Equal(["等你審查 mockup v2", "等你審查規格，準備定稿"], items.Select(i => i.TitleText));
        items[0].OpenCommand.Execute(null);
        items[1].OpenCommand.Execute(null);
        Assert.Equal([("w1", ReviewStopKind.Mockup), ("w1", ReviewStopKind.SpecFinal)], opened);

        places.Show(stops: [Mockup, Final], answers:
        [
            new ReviewStopAnswer("mockup-v2", ReviewStopAnswerState.Accepted, null, null, Now),
            new ReviewStopAnswer("spec-final", ReviewStopAnswerState.Approved, null, 1, Now),
        ]);
        Assert.Empty(inbox.Sections);
    }

    [Fact]
    [Trait("AC", "inbox.review-stop")]
    public void OpenStop_ShowsTheTabWhereItIsAnswered()
    {
        using var places = new Places();
        places.Show(stops: [Mockup, Final]);
        var page = places.Page;

        page.OpenStop("w1", ReviewStopKind.Mockup);
        Assert.Equal(("w1", DetailTab.Sketch), (page.WorkspaceId, page.SelectedTab));

        page.OpenStop("w1", ReviewStopKind.SpecFinal);
        Assert.Equal(DetailTab.Spec, page.SelectedTab);
    }

    private sealed record Situation(string Name, Action<Places> Arrange, string Key, string? Reason, BannerState Banner);

    private sealed class Opener(List<(string, ReviewStopKind)> opened) : IReviewStopOpener
    {
        public void OpenStop(string workspaceId, ReviewStopKind kind) => opened.Add((workspaceId, kind));
    }

    // Workspace w1 of repository a, the current one of an open group, as every page shows it.
    private sealed class Places : IDisposable
    {
        private readonly DetailHarness _fakes = new();
        private readonly Lazy<WorkspaceDetailViewModel> _page;

        public Places()
        {
            H.Open.Open(GroupHarness.Group);
            H.Open.Enter(A);
            H.Hub.Apply(new RepositoryOpened(A, Now));
            List = new WorkspacesViewModel(H.Hub, new FakeWorkspaceSource(), H.Localizer, H.Time);
            _page = new Lazy<WorkspaceDetailViewModel>(() =>
            {
                var page = new WorkspaceDetailViewModel(
                    H.Hub, _fakes.Details, _fakes.Navigation, _fakes.Folders, _fakes.Terminal, H.Localizer, H.Time, null, null, null, null, null, null, null, null);
                page.Open("w1");
                return page;
            });
        }

        public GroupHarness H { get; } = new();

        public WorkspacesViewModel List { get; }

        public WorkspaceRowViewModel Row => Assert.Single(List.Groups.SelectMany(g => g.Rows));

        public WorkspaceDetailViewModel Page => _page.Value;

        public void Show(
            AgentActivity activity = AgentActivity.Idle,
            string phase = "spec",
            ReqView? req = null,
            VerifyList? verify = null,
            ReviewStop[]? stops = null,
            ReviewStopAnswer[]? answers = null)
        {
            H.Hub.Apply(new WorkspacesListed([GroupHarness.Ws(A, "w1", phase, activity, activity == AgentActivity.Idle ? null : Now)], Now));
            H.Hub.Apply(new DetailsRead("w1", req ?? DetailHarness.Req(), verify ?? DetailHarness.Verify(), Now) { Stops = stops ?? [], StopAnswers = answers ?? [] });
        }

        public void OpenLead() => H.Hub.Apply(new AgentSessionOpened(Lead, "w1", "w1-lead", Now));

        public void Ask() => H.Hub.Apply(new PermissionRequested(InboxHub.Ask(Lead, "p1", "dotnet build", PermissionRisk.Normal), Now));

        public void FailLead() => H.Hub.Apply(new AgentSessionEnded(Lead, false, 1, "boom", Now));

        public void Merge() => H.Hub.Apply(new MergesChecked(["w1"], Now));

        public InboxViewModel Inbox(IReviewStopOpener opener) =>
            new(H.Hub, new FakeAgentSessions(), new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(),
                H.Localizer, H.Time, stops: opener);

        public void Dispose() => H.Dispose();
    }
}
