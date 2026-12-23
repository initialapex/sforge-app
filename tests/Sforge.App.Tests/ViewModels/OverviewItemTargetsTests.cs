using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.IssuesHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What the pages do with the item that 總覽 asks for, and the cards of repositories as sforge.exe really lists them.</summary>
public sealed class OverviewItemTargetsTests
{
    [Fact]
    [Trait("AC", "overview.lists")]
    public void ARepositoryWithoutSforge_IsUnreadable_AlthoughItsListSucceeds()
    {
        using var group = new GroupHarness();
        group.Open.Open(GroupHarness.Group);
        group.Open.Enter(GroupHarness.A);
        group.Hub.Apply(new RepositoryOpened(GroupHarness.A, GroupHarness.Now));
        group.Files.Files.Remove(GroupHarness.B + @"\.sforge.json");

        group.Read(GroupHarness.B, []);

        var card = group.Overview.Repositories.Single(r => r.Path == GroupHarness.B);
        Assert.True(card.IsUnreadable);
        Assert.Equal("讀不到：這個 repo 還沒啟用 sforge", card.StateText);
    }

    [Fact]
    [Trait("AC", "overview.waiting")]
    public void AListWithoutItsWorkspacesRead_IsNotYetNothingToDo()
    {
        using var group = new GroupHarness();
        group.Open.Open(GroupHarness.Group with { Folders = [GroupHarness.A, GroupHarness.B] });
        group.Open.Enter(GroupHarness.A);
        group.Hub.Apply(new RepositoryOpened(GroupHarness.A, GroupHarness.Now));
        group.Hub.Apply(new WorkspacesListed([], GroupHarness.Now));

        group.Read(GroupHarness.B, [GroupHarness.Ws(GroupHarness.B, "b1")]);

        var overview = group.Overview;
        Assert.Equal("讀取中…", overview.Repositories.Single(r => r.Path == GroupHarness.B).StateText);
        Assert.Null(overview.NothingWaitingText);
        Assert.Equal(1, overview.WorkspaceCount);

        group.Read(GroupHarness.B, [GroupHarness.Ws(GroupHarness.B, "b1")], [GroupHarness.Asks("b1", 1)]);

        Assert.Equal("1 件等你", overview.Repositories.Single(r => r.Path == GroupHarness.B).StateText);
        Assert.Null(overview.NothingWaitingText);

        group.Read(GroupHarness.B, [GroupHarness.Ws(GroupHarness.B, "b1")], [GroupHarness.Asks("b1", 0)]);

        Assert.NotNull(overview.NothingWaitingText);
    }

    [Fact]
    [Trait("AC", "overview.open-item")]
    public async Task AnIssue_IsSelectedOnceTheListIsRead()
    {
        var harness = new IssuesHarness();
        harness.Returns(Issue(58, "Inbox count"), Issue(57, "Show the PR link"));
        var page = harness.Create();
        var focused = new List<int>();
        page.RowFocusRequested += (_, row) => focused.Add(row.Number);

        page.ShowIssue(57);
        await page.ShowAsync();
        await page.ShowAsync();

        Assert.Equal(57, page.SelectedRow?.Number);
        Assert.Equal([57], focused);
    }

    [Fact]
    [Trait("AC", "overview.open-item")]
    public async Task AnIssueThatIsNotListedAnyMore_LeavesThePageAsItIs()
    {
        var harness = new IssuesHarness();
        harness.Returns(Issue(58, "Inbox count"));
        var page = harness.Create();
        var focused = 0;
        page.RowFocusRequested += (_, _) => focused++;

        page.ShowIssue(57);
        await page.ShowAsync();

        Assert.Equal(0, focused);
        Assert.Equal([58], page.Rows.Select(r => r.Number));
    }

    [Fact]
    [Trait("AC", "groups.switch")]
    public async Task TheOverview_IsRefreshedByItsKey_OnlyWhileItShows()
    {
        using var group = new GroupHarness();
        group.Sforge.Then(Doctor.AllOk(GroupHarness.A));
        var window = group.Window();
        await window.OpenGroupAsync(GroupHarness.Group);

        group.Shell.CurrentViewModel = group.Overview;
        Assert.True(window.RefreshOverviewCommand.CanExecute(null));

        group.Shell.CurrentViewModel = null;

        Assert.False(window.RefreshOverviewCommand.CanExecute(null));
    }
}
