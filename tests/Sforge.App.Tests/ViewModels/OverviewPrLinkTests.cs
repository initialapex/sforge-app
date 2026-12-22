using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The row of a waiting PR / MR card on 總覽 opens its page (overview-control); no other row has the button.</summary>
public sealed class OverviewPrLinkTests : IDisposable
{
    private const string A = GroupHarness.A;
    private const string B = GroupHarness.B;
    private const string C = GroupHarness.C;
    private const string MrUrl = "https://gitlab.example.com/g/p/-/merge_requests/7";

    private readonly GroupHarness _h = new();
    private readonly List<OverviewTarget> _opened = [];

    public OverviewPrLinkTests()
    {
        _h.Open.Open(GroupHarness.Group);
        _h.Open.Enter(A);
        _h.Hub.Apply(new RepositoryOpened(A, GroupHarness.Now));
        _h.Overview.OpenRequested += (_, target) => _opened.Add(target);
    }

    public void Dispose() => _h.Dispose();

    private void Prompt(string repository, string workspace, Func<Guid, PermissionAsked> ask)
    {
        var session = Guid.NewGuid();
        _h.Hub.Apply(new AgentSessionOpened(session, workspace, workspace + "-lead", GroupHarness.Now) { Repository = repository });
        _h.Hub.Apply(new PermissionRequested(ask(session), GroupHarness.Now));
    }

    [Fact]
    [Trait("AC", "overview.pr-link")]
    public void EachPrRow_OpensItsOwnPage_AndTheRowStillOpensTheInbox()
    {
        _h.Read(B, [GroupHarness.Ws(B, "b1", "pr")]);
        _h.Read(C, [GroupHarness.Ws(C, "c1", "pr")]);
        Prompt(B, "b1", s => PrCardAsk(s, "pr"));
        Prompt(C, "c1", s => Card(s, "mr", "MR", $"MR !7 is open: {MrUrl}. Merged?", "已合併，結案", "要再改"));

        var pr = _h.Overview.Waiting.Single(w => w.Repository == "b");
        var mr = _h.Overview.Waiting.Single(w => w.Repository == "c");
        Assert.Equal(("開啟 PR #41 ↗", "OverviewWaitingOpenPr-b-stops-b1"), (pr.OpenPrText, pr.OpenPrAutomationId));
        Assert.Equal(("開啟 MR !7 ↗", "OverviewWaitingOpenPr-c-stops-c1"), (mr.OpenPrText, mr.OpenPrAutomationId));

        mr.OpenPrCommand!.Execute(null);
        pr.OpenPrCommand!.Execute(null);

        Assert.Equal([MrUrl, "https://github.com/o/r/pull/41"], _h.Links.Opened);
        Assert.Empty(_opened);
        Assert.Equal(2, _h.Overview.Waiting.Count);

        pr.OpenCommand.Execute(null);

        Assert.Equal([new InboxTarget(B, InboxSectionKey.Stops, "b1", null)], _opened);
        Assert.Equal(2, _h.Links.Opened.Count);
    }

    [Fact]
    [Trait("AC", "overview.pr-link-only-pr")]
    public void AmongAllKindsOfRows_OnlyThePrCardHasTheButton()
    {
        _h.Read(
            B,
            [GroupHarness.Ws(B, "pr", "pr"), GroupHarness.Ws(B, "plain"), GroupHarness.Ws(B, "permission"), GroupHarness.Ws(B, "decide"), GroupHarness.Ws(B, "verify", "verify"), GroupHarness.Ws(B, "close", "pr")],
            [GroupHarness.Asks("decide", 1), GroupHarness.Asks("verify", 0) with { Verify = InboxHub.Verify(InboxHub.Manual("m1", ok: false)) }],
            merged: ["close"]);
        Prompt(B, "pr", s => PrCardAsk(s, "r1"));
        Prompt(B, "plain", s => Card(s, "r2", "範圍", "See https://github.com/o/r/pull/41 first?", "小", "大"));
        Prompt(B, "permission", s => InboxHub.Ask(s, "r3", "gh pr view https://github.com/o/r/pull/41", PermissionRisk.Normal));

        var rows = _h.Overview.Waiting;

        Assert.Equal(
            ["Title close", "Title decide", "Title permission", "Title plain", "Title pr", "Title verify"],
            rows.Select(r => r.Title).Order(StringComparer.Ordinal));
        Assert.Equal(["Title pr"], rows.Where(r => r.OpenPrText is not null).Select(r => r.Title));
        Assert.Equal(["Title pr"], rows.Where(r => r.OpenPrCommand is not null).Select(r => r.Title));
    }
}
