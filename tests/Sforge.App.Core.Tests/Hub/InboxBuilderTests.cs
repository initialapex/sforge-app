using Sforge.App.Core.Hub;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;
using static Sforge.App.Core.Tests.Fakes.InboxFixture.Sections;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The inbox derived from one snapshot (inbox-model, open-card-rule, terminal-wait-rule, rail-count).</summary>
public sealed class InboxBuilderTests
{
    private static InboxSection Section(Inbox inbox, InboxSectionKey key) => Assert.Single(inbox.Sections, s => s.Key == key);

    [Fact]
    [Trait("AC", "inbox.sections")]
    public void Sections_InOrder_WithTheirItems()
    {
        var inbox = InboxBuilder.Build(State());

        Assert.Equal([InboxSectionKey.Stops, InboxSectionKey.Decide, InboxSectionKey.Verify, InboxSectionKey.Close], inbox.Sections.Select(s => s.Key));

        var stops = Section(inbox, InboxSectionKey.Stops).Items;
        Assert.Equal(4, stops.Count);
        Assert.Equal("p1", Assert.IsType<PermissionItem>(stops[0]).Permission.Ask.RequestId);
        Assert.Equal("p2", Assert.IsType<PermissionItem>(stops[1]).Permission.Ask.RequestId);
        Assert.Equal(S2, Assert.IsType<FailedSessionItem>(stops[2]).Session.SessionId);
        Assert.Equal(W3.Id, Assert.IsType<TerminalWaitItem>(stops[3]).Workspace.Id);

        var decide = Section(inbox, InboxSectionKey.Decide).Items;
        Assert.Equal([W4.Id, W7.Id], decide.Select(i => i.WorkspaceId));
        Assert.Equal(["a", "b"], Assert.IsType<DecisionGroupItem>(decide[0]).Cards.Select(c => c.Name));
        Assert.Equal(["q"], Assert.IsType<DecisionGroupItem>(decide[1]).Cards.Select(c => c.Name));

        var verify = Assert.Single(Section(inbox, InboxSectionKey.Verify).Items);
        Assert.Equal(W5.Id, verify.WorkspaceId);

        var close = Assert.IsType<CloseItem>(Assert.Single(Section(inbox, InboxSectionKey.Close).Items));
        Assert.Equal(W6.Id, close.Workspace.Id);
        Assert.Equal("develop", close.BaseBranch);
    }

    [Fact]
    [Trait("AC", "inbox.sections")]
    public void PermissionItems_BelongToTheirSessionsWorkspace()
    {
        var inbox = InboxBuilder.Build(State());

        var permissions = Section(inbox, InboxSectionKey.Stops).Items.OfType<PermissionItem>();
        Assert.All(permissions, p => Assert.Equal(W1.Id, p.WorkspaceId));
    }

    [Fact]
    [Trait("AC", "inbox.sections")]
    public void AWorkspaceWithACard_HasNoTerminalWait_AndAnAppSessionHasNone()
    {
        var inbox = InboxBuilder.Build(State());

        var waits = Section(inbox, InboxSectionKey.Stops).Items.OfType<TerminalWaitItem>().Select(t => t.Workspace.Id);
        Assert.Equal([W3.Id], waits);
    }

    [Fact]
    [Trait("AC", "inbox.sections")]
    public void SectionCounts_AndTheRailCount()
    {
        var inbox = InboxBuilder.Build(State());

        Assert.Equal([4, 3, 1, 1], inbox.Sections.Select(s => s.Count));
        Assert.Equal(9, inbox.Count);
        Assert.True(inbox.IsReady);
    }

    [Fact]
    [Trait("AC", "inbox.sections")]
    public void OnlyTheTerminalWaitLeft_OnlyTheStopsSection()
    {
        var state = new HubState(Repo, [W3], true, false, Now, null) { Details = new Dictionary<string, WorkspaceDetail> { [W3.Id] = Detail(W3.Id) } };

        var inbox = InboxBuilder.Build(state);

        var section = Assert.Single(inbox.Sections);
        Assert.Equal(InboxSectionKey.Stops, section.Key);
        Assert.IsType<TerminalWaitItem>(Assert.Single(section.Items));
        Assert.Equal(1, inbox.Count);
    }

    [Fact]
    [Trait("AC", "inbox.sections")]
    public void NothingWaits_NoSection()
    {
        var idle = Ws("20261211-idle");
        var state = new HubState(Repo, [idle], true, false, Now, null) { Details = new Dictionary<string, WorkspaceDetail> { [idle.Id] = Detail(idle.Id) } };

        var inbox = InboxBuilder.Build(state);

        Assert.Empty(inbox.Sections);
        Assert.Equal(0, inbox.Count);
        Assert.True(inbox.IsReady);
    }

    [Fact]
    [Trait("AC", "workspaces.badges")]
    public void PerWorkspaceCounts_ForTheBadges()
    {
        var inbox = InboxBuilder.Build(State());

        Assert.Equal(2, inbox.ByWorkspace[W4.Id].Decisions);
        Assert.Equal(1, inbox.ByWorkspace[W7.Id].Decisions);
        Assert.Equal(2, inbox.ByWorkspace[W1.Id].Permissions);
        Assert.True(inbox.ByWorkspace[W1.Id].AnyRiskyPermission);
        Assert.Equal(1, inbox.ByWorkspace[W5.Id].ManualCases);
        Assert.True(inbox.ByWorkspace[W6.Id].Merged);
        Assert.True(inbox.ByWorkspace[W2.Id].Failed);

        // A terminal wait has no badge: w3 counts nothing.
        var w3 = inbox.ByWorkspace.GetValueOrDefault(W3.Id) ?? new WorkspaceInboxCounts(0, 0, false, 0, false, false);
        Assert.Equal(new WorkspaceInboxCounts(0, 0, false, 0, false, false), w3);
    }

    [Fact]
    [Trait("AC", "inbox.cards")]
    public void ACardWaitingForAnEntryThatLeftOpen_IsShown()
    {
        var w4 = Ws("w4", "spec", AgentActivity.Waiting);
        var state = new HubState(Repo, [w4], true, false, Now, null)
        {
            Details = new Dictionary<string, WorkspaceDetail> { [w4.Id] = Detail(w4.Id, Req([Open("c", after: "b")])) },
        };

        var inbox = InboxBuilder.Build(state);

        var group = Assert.IsType<DecisionGroupItem>(Assert.Single(Section(inbox, InboxSectionKey.Decide).Items));
        Assert.Equal(["c"], group.Cards.Select(c => c.Name));
    }

    private static HubState VerifyState(params (WorkspaceInfo Workspace, WorkspaceDetail Detail)[] workspaces) =>
        new(Repo, [.. workspaces.Select(w => w.Workspace)], true, false, Now, null)
        {
            Details = workspaces.ToDictionary(w => w.Workspace.Id, w => w.Detail),
        };

    [Fact]
    [Trait("AC", "inbox.verify-item")]
    public void ManualCasesNotPassedAtHead_InVerifyAndPr_NotInImplement()
    {
        var w5 = Ws("w5", "verify");
        var w8 = Ws("w8", "implement");
        var w9 = Ws("w9", "pr");
        var state = VerifyState(
            (w5, Detail(w5.Id, verify: Verify(Manual("m1", ok: false, recorded: false), Manual("m2", ok: true), Auto("x", ok: false)))),
            (w8, Detail(w8.Id, verify: Verify(Manual("m8", ok: false, recorded: false)))),
            (w9, Detail(w9.Id, verify: Verify(Manual("m9", ok: true, atHead: false)))));

        var inbox = InboxBuilder.Build(state);

        var items = Section(inbox, InboxSectionKey.Verify).Items.Cast<VerifyItem>().ToList();
        Assert.Equal([w5.Id, w9.Id], items.Select(i => i.Workspace.Id));
        Assert.Equal(["m1"], items[0].ManualCaseIds);
        Assert.Equal(["m9"], items[1].ManualCaseIds);
    }

    [Fact]
    [Trait("AC", "inbox.verify-item")]
    public void ManualCaseRecordedAtHead_LeavesTheInbox()
    {
        var w5 = Ws("w5", "verify");
        var state = VerifyState((w5, Detail(w5.Id, verify: Verify(Manual("m1", ok: true), Manual("m2", ok: true), Auto("x", ok: false)))));

        var inbox = InboxBuilder.Build(state);

        Assert.Empty(inbox.Sections);
    }

    [Fact]
    [Trait("AC", "inbox.page-states")]
    public void AListedWorkspaceWithoutDetails_IsNotReady()
    {
        var a = Ws("a");
        var b = Ws("b");
        var state = new HubState(Repo, [a, b], true, false, Now, null) { Details = new Dictionary<string, WorkspaceDetail> { [a.Id] = Detail(a.Id) } };

        Assert.False(InboxBuilder.Build(state).IsReady);
    }

    [Fact]
    [Trait("AC", "inbox.page-states")]
    public void AFailedRead_CountsAsRead()
    {
        var a = Ws("a");
        var b = Ws("b");
        var state = new HubState(Repo, [a, b], true, false, Now, null)
        {
            Details = new Dictionary<string, WorkspaceDetail> { [a.Id] = Detail(a.Id), [b.Id] = new WorkspaceDetail(b.Id, null, null, Now, "boom") },
        };

        Assert.True(InboxBuilder.Build(state).IsReady);
    }

    [Fact]
    [Trait("AC", "inbox.page-states")]
    public void BeforeTheFirstList_IsNotReady()
    {
        var state = HubState.Empty with { RepositoryPath = Repo };

        Assert.False(InboxBuilder.Build(state).IsReady);
    }
}
