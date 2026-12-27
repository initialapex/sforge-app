using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.Views;

/// <summary>The PR / MR link as a row of the workspaces draws it.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class PrLinkViewTests
{
    private const string PrButton = "WorkspaceOpenPr-b-b1";
    private const string PrUrl = "https://github.com/o/r/pull/41";

    [Fact]
    [Trait("AC", "overview.pr-link")]
    public void TheButton_ShowsOnThePrRowOnly_AndOpensThePage() => Shown((h, host) =>
    {
        List<OpenTarget> opened = [];
        h.List.OpenRequested += (_, target) => opened.Add(target);

        Assert.True(host.Shows("WorkspaceRow-b-b1"));
        Assert.True(host.Shows("WorkspaceRow-c-c1"));
        Assert.True(host.Shows(PrButton));
        Assert.False(host.Shows("WorkspaceOpenPr-c-c1"));

        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(host[PrButton]).GetPattern(PatternInterface.Invoke)).Invoke();
        ViewHost.Drain();

        Assert.Equal([PrUrl], h.Links.Opened);
        Assert.Empty(opened);
    });

    [Fact]
    [Trait("AC", "overview.pr-link-keyboard")]
    public void TheButton_KeepsTheFocus_WhenTheListUpdates() => Shown((h, host) =>
    {
        Assert.True(host[PrButton].Focus());
        var before = h.List.Rows();

        h.Time.Advance(TimeSpan.FromMinutes(5));
        h.Read(GroupHarness.C, [GroupHarness.Ws(GroupHarness.C, "c1"), GroupHarness.Ws(GroupHarness.C, "c2")], [GroupHarness.Asks("c2", 1)]);
        ViewHost.Drain();

        Assert.NotSame(before[0], h.List.Rows()[0]);
        Assert.Equal(3, h.List.Rows().Count);
        Assert.Equal(PrButton, ViewHost.Focused);
    });

    // b1's agent waits on a PR card, c1's on a plain question.
    private static void Shown(Action<GroupHarness, ViewHost> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new GroupHarness();
        h.Open.Open(GroupHarness.Group);
        h.Open.Enter(GroupHarness.A);
        h.Hub.Apply(new RepositoryOpened(GroupHarness.A, GroupHarness.Now));
        h.Read(GroupHarness.B, [GroupHarness.Ws(GroupHarness.B, "b1", "pr")]);
        h.Read(GroupHarness.C, [GroupHarness.Ws(GroupHarness.C, "c1")]);
        var (b, c) = (Guid.NewGuid(), Guid.NewGuid());
        h.Hub.Apply(new AgentSessionOpened(b, "b1", "b1-lead", GroupHarness.Now) { Repository = GroupHarness.B });
        h.Hub.Apply(new AgentSessionOpened(c, "c1", "c1-lead", GroupHarness.Now) { Repository = GroupHarness.C });
        h.Hub.Apply(new PermissionRequested(PrCardAsk(b, "pr"), GroupHarness.Now));
        h.Hub.Apply(new PermissionRequested(Card(c, "q", "範圍", "Which scope?", "小", "大"), GroupHarness.Now));
        using var host = new ViewHost(new WorkspacesView { DataContext = h.List });
        test(h, host);
    });
}
