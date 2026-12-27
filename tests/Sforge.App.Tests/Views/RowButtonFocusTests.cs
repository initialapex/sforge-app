using System.Windows;
using System.Windows.Media;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.Views;

/// <summary>Where the focus goes from a button of a row when an update takes it away (overview-keyboard).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class RowButtonFocusTests
{
    private const string FirstRow = "WorkspaceRow-b-b1";
    private const string FirstButton = "WorkspaceOpen-b-b1";

    [Fact]
    public void ARowThatStopsWaiting_KeepsTheFocusOnItsButton() => OnTheButton((h, host) =>
    {
        h.Hub.Apply(new PermissionResolved("q", GroupHarness.Now) { Answer = PermissionAnswer.AllowOnce });
        ViewHost.Drain();

        Assert.False(h.List.Rows().Single(r => r.Id == "b1").IsWaiting);
        Assert.Equal(FirstButton, ViewHost.Focused);
    });

    [Fact]
    public void ARowThatMoves_KeepsTheFocusOnItsButton() => OnTheButton((h, host) =>
    {
        var list = (WorkListBox)host["WorkspacesListBox"];

        list.Rows = h.List.Rows().Reverse().ToList();
        ViewHost.Drain();

        Assert.Equal(FirstButton, ViewHost.Focused);
    });

    [Fact]
    public void WhenTheRowIsGone_TheRowInItsPlaceTakesTheFocus() => OnTheButton((h, host) =>
    {
        h.Hub.Apply(new PermissionResolved("q", GroupHarness.Now));
        h.Read(GroupHarness.B, [GroupHarness.Ws(GroupHarness.B, "b2")]);
        ViewHost.Drain();

        Assert.False(host.Shows(FirstRow));
        Assert.Equal("WorkspaceRow-b-b2", ViewHost.Focused);
    });

    // The agents of b1 and b2 wait on a question each; the focus is on 開啟 of the first.
    private static void OnTheButton(Action<GroupHarness, ViewHost> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new GroupHarness();
        h.Open.Open(GroupHarness.Group);
        h.Open.Enter(GroupHarness.A);
        h.Hub.Apply(new RepositoryOpened(GroupHarness.A, GroupHarness.Now));
        h.Read(GroupHarness.B, [GroupHarness.Ws(GroupHarness.B, "b1"), GroupHarness.Ws(GroupHarness.B, "b2")]);
        var session = Guid.NewGuid();
        h.Hub.Apply(new AgentSessionOpened(session, "b1", "b1-lead", GroupHarness.Now) { Repository = GroupHarness.B });
        h.Hub.Apply(new PermissionRequested(Card(session, "q", "範圍", "Which scope?", "小", "大"), GroupHarness.Now));
        var other = Guid.NewGuid();
        h.Hub.Apply(new AgentSessionOpened(other, "b2", "b2-lead", GroupHarness.Now) { Repository = GroupHarness.B });
        h.Hub.Apply(new PermissionRequested(Card(other, "q2", "範圍", "Which scope?", "小", "大"), GroupHarness.Now));

        using var host = new ViewHost(new WorkspacesView { DataContext = h.List });
        Assert.True(host[FirstButton].Focus());
        ViewHost.Drain();

        test(h, host);
    });
}
