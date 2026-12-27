using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The workspaces as they are drawn: one list, with the reason in the row.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class OneListViewTests
{
    [Fact]
    [Trait("AC", "overview.one-row")]
    public void TheReasonIsInTheRow_AndWhatElseWaitsInItsTooltip() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        h.Open.Open(OneListHarness.Group);
        h.Open.Enter(A);
        h.Hub.Apply(new Sforge.App.Core.Hub.RepositoryOpened(A, Now));
        h.Put(A, new Shop("a-idle"));
        h.Put(B, new Shop("b-both") { Questions = 2 });
        h.Put(C);
        h.AskPermission(h.Agent(B, "b-both"));

        using var host = new ViewHost(new WorkspacesView { DataContext = h.Workspaces });

        Assert.True(host.Shows("WorkspaceRow-tools-b-both"));
        Assert.True(host.Shows("WorkspaceReason-tools-b-both"));
        var row = h.Workspaces.Rows().Single(r => r.Id == "b-both");
        Assert.False(string.IsNullOrEmpty(row.OtherText));
        Assert.Contains(row.OtherText, row.ToolTipText, StringComparison.Ordinal);
        Assert.True(host.Shows("WorkspaceRow-app-a-idle"));
        Assert.False(host.Shows("WorkspaceReason-app-a-idle"));
    });
}
