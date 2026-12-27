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
/// What waits for the developer reads the same in the workspace list, the overview and the detail page
/// (waiting-scope, stop-reason-place, overview-other-reasons decisions).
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
        Assert.Equal(("等你審查規格，準備定稿", null), (places.Row.ReasonText, places.Row.OtherText));
        Assert.Equal("等你", places.Row.StateText);

        places.Show(stops: [Final], answers: [new ReviewStopAnswer("spec-final", ReviewStopAnswerState.Approved, null, 1, Now)]);

        Assert.Equal(["idle"], places.List.Groups.Select(g => g.Key));
        Assert.Equal((null, null), (places.Row.ReasonText, places.Row.OtherText));
    }

    [Fact]
    [Trait("AC", "workspaces.review-stop")]
    public void TheBadge_NamesTheMockupVersion_OrHowManyItemsToConfirm()
    {
        using var places = new Places();
        places.Show(stops: [Mockup]);
        Assert.Equal(("等你審查 mockup v2", null), (places.Row.ReasonText, places.Row.OtherText));

        var needed = DetailHarness.Req(
            decisions: [StopHarness.NeededDecision("a", "A")],
            cases: [StopHarness.NeededCase("x.one"), StopHarness.NeededCase("x.two"), DetailHarness.Case("x.three")]);
        places.Show(req: needed, stops: [Mid]);
        Assert.Equal(("等你確認 3 個低信心項目", null), (places.Row.ReasonText, places.Row.OtherText));
    }

    // ---------- workspaces.same-rule ----------

    [Fact]
    [Trait("AC", "workspaces.same-rule")]
    public void TheList_AndTheBanner_SayTheSame()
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

        var expected = situations.Select(s => (s.Name, List: s.Key, s.Reason, s.Banner));
        var actual = situations.Select(s =>
        {
            using var places = new Places();
            s.Arrange(places);
            return (s.Name, List: places.Row.StateKey, places.Row.ReasonText, places.Page.Banner!.State);
        }).ToList();

        Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second));
    }

    // ---------- overview.review-stop ----------

    [Fact]
    [Trait("AC", "overview.review-stop")]
    public void AStopOfTheCurrentRepository_StandsOnTop()
    {
        using var places = new Places();
        places.Show(stops: [Final]);

        AssertWaits(places.H, A, "a");

        places.Show(req: DetailHarness.Req(open: [DetailHarness.Open("q1"), DetailHarness.Open("q2")]));
        Assert.Equal("2 題等你決定", Assert.Single(places.H.List.Rows()).ReasonText);
    }

    [Fact]
    [Trait("AC", "overview.review-stop")]
    public void AStopOfAnotherRepository_StandsOnTop()
    {
        using var places = new Places();
        places.H.Read(B, [GroupHarness.Ws(B, "w1", "spec")], [GroupHarness.Asks("w1", 0) with { Stops = [Final] }]);

        AssertWaits(places.H, B, "b");
    }

    private static void AssertWaits(GroupHarness h, string repository, string key)
    {
        var section = h.List.Repositories.Single(r => r.Path == repository);
        var row = Assert.Single(h.List.Rows());
        Assert.Same(row, Assert.Single(Assert.Single(h.List.Groups).Rows));
        Assert.Equal((repository, "waiting", "等你", "等你審查規格，準備定稿"), (row.Repository, row.StateKey, row.StateText, row.ReasonText));
        Assert.Equal((key, "等你 1 在上面"), (section.Key, section.StateText));
        Assert.Equal("1 件等你", h.Status.Repositories.Single(r => r.Path == repository).StateText);
    }

    // ---------- inbox.review-stop ----------

    [Fact]
    [Trait("AC", "inbox.review-stop")]
    public void TwoStops_AreOneRow_WithTheMockupFirst_AndGoWithTheAnswers()
    {
        using var places = new Places();
        places.Show(AgentActivity.Waiting, stops: [Mockup, Final]);

        Assert.Equal(("waiting", 1), (Assert.Single(places.List.Groups).Key, WorkRows.CountWaiting(places.H.Hub.State)));
        Assert.Equal(("等你審查 mockup v2", "另有 審查規格"), (places.Row.ReasonText, places.Row.OtherText));

        places.Show(stops: [Mockup, Final], answers:
        [
            new ReviewStopAnswer("mockup-v2", ReviewStopAnswerState.Accepted, null, null, Now),
            new ReviewStopAnswer("spec-final", ReviewStopAnswerState.Approved, null, 1, Now),
        ]);
        Assert.Equal((null, null, 0), (places.Row.ReasonText, places.Row.OtherText, WorkRows.CountWaiting(places.H.Hub.State)));
    }

    private sealed record Situation(string Name, Action<Places> Arrange, string Key, string? Reason, BannerState Banner);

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

        public void Dispose() => H.Dispose();
    }
}
