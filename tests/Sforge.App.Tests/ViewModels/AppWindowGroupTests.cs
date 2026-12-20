using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The window with a repository group: opening, switching, and opening what the overview shows.</summary>
public sealed class AppWindowGroupTests : IDisposable
{
    private const string A = GroupHarness.A;
    private const string B = GroupHarness.B;
    private const string C = GroupHarness.C;

    private readonly GroupHarness _h = new();

    public void Dispose() => _h.Dispose();

    private string[] Rail => [.. _h.Shell.NavigationItems.Select(i => i.AutomationId)];

    private async Task<AppWindowViewModel> OpenedAsync()
    {
        var window = _h.Window();
        await window.OpenGroupAsync(GroupHarness.Group);
        return window;
    }

    [Fact]
    [Trait("AC", "groups.open")]
    public async Task AGroup_OpensAtItsFirstRepository_WithTheOverviewOnTopOfTheRail()
    {
        var window = await OpenedAsync();

        Assert.True(window.IsShellVisible);
        Assert.Equal((A, "a", "g1"), (window.RepositoryPath, window.RepositoryName, window.Group?.Id));
        Assert.Equal(["NavOverview", "NavInbox", "NavWorkspaces", "NavIssues", "NavChat", "NavNotes"], Rail);
        Assert.Equal("NavOverview", _h.Shell.SelectedNavigationItem?.AutomationId);
        Assert.Equal(typeof(OverviewViewModel), _h.Navigation.Requested[^1]);
        Assert.Equal([B, C], _h.Feeds.Where(f => !f.Value.Disposed).Select(f => f.Key).Order());

        // The first full read must not move the developer to the inbox: the overview shows what waits.
        _h.Hub.Apply(new WorkspacesListed([GroupHarness.Ws(A, "a1")], GroupHarness.Now));
        _h.Hub.Apply(new DetailsRead("a1", GroupHarness.Asks("a1", 1).Req, null, GroupHarness.Now));
        Assert.Equal("NavOverview", _h.Shell.SelectedNavigationItem?.AutomationId);
    }

    [Theory]
    [InlineData(false, B)]
    [InlineData(true, A)]
    [Trait("AC", "groups.open")]
    public async Task AGroup_OpensAtItsLastRepository_UnlessThatFolderIsGone(bool gone, string expected)
    {
        var window = _h.Window();
        if (gone)
        {
            _h.Files.Directories.Remove(B);
        }

        await window.OpenGroupAsync(GroupHarness.Group with { Last = B });

        Assert.Equal(expected, window.RepositoryPath);
    }

    [Fact]
    [Trait("AC", "groups.open")]
    public async Task TheCurrentRepository_IsTheOneTheGroupOpensAtNextTime()
    {
        var window = await OpenedAsync();

        await window.SwitchRepositoryAsync(C);

        Assert.Equal(C, _h.Store.Load()[0].Last);
    }

    [Fact]
    [Trait("AC", "groups.open")]
    public async Task ASingleRepository_HasNoOverview_AndLeavesTheGroup()
    {
        var window = await OpenedAsync();

        await window.OpenFolderAsync(B);

        Assert.Null(window.Group);
        Assert.Equal(["NavInbox", "NavWorkspaces", "NavIssues", "NavChat", "NavNotes"], Rail);
        Assert.Equal("NavWorkspaces", _h.Shell.SelectedNavigationItem?.AutomationId);
        Assert.All(_h.Feeds.Values, f => Assert.True(f.Disposed));
        Assert.Empty(window.RepoMenu!.Repositories);
    }

    [Fact]
    [Trait("AC", "groups.open")]
    public async Task ChangeFolder_GoesToTheStartScreen_AndStopsTheGroup()
    {
        var window = await OpenedAsync();

        window.RepoMenu!.ChangeFolderCommand.Execute(null);

        Assert.IsType<StartViewModel>(window.Page);
        Assert.Null(window.Group);
        Assert.All(_h.Feeds.Values, f => Assert.True(f.Disposed));

        // The group opens again from there, at the overview.
        ((StartViewModel)window.Page!).Groups[0].OpenCommand.Execute(null);
        await Task.Yield();
        Assert.Equal("g1", window.Group?.Id);
        Assert.Equal("NavOverview", _h.Shell.SelectedNavigationItem?.AutomationId);
    }

    [Fact]
    [Trait("AC", "groups.switch")]
    public async Task ASwitch_ChangesEverythingButThePage()
    {
        var window = await OpenedAsync();
        _h.Read(B, [GroupHarness.Ws(B, "b1")]);
        _h.Shell.SelectedNavigationItem = _h.Shell.NavigationItems.Single(i => i.AutomationId == "NavIssues");

        await window.SwitchRepositoryAsync(B);

        Assert.Equal((B, "b"), (window.RepositoryPath, window.RepositoryName));
        Assert.Equal("b1", Assert.Single(_h.Hub.State.Workspaces).Id);
        Assert.Equal(B, _h.Closer.Used[^1].Repository);
        Assert.Equal(B, _h.IssueSource.Used[^1].Repository);
        Assert.Equal("NavIssues", _h.Shell.SelectedNavigationItem?.AutomationId);
        Assert.Equal("g1", window.Group?.Id);
        Assert.Equal([A, C], _h.Feeds.Where(f => !f.Value.Disposed).Select(f => f.Key).Order());
    }

    [Fact]
    [Trait("AC", "groups.switch")]
    public async Task ASwitchOnAWorkspacesDetail_FallsBackToTheWorkspaces()
    {
        var window = await OpenedAsync();
        _h.Shell.SelectedNavigationItem = _h.Shell.NavigationItems.Single(i => i.AutomationId == "NavWorkspaces");
        _h.Navigation.Requested.Clear();

        await window.SwitchRepositoryAsync(B);

        // The rail item stays; the page it stands for shows again, in place of a detail page opened from it.
        Assert.Equal([typeof(WorkspacesViewModel)], _h.Navigation.Requested);
    }

    [Fact]
    [Trait("AC", "groups.switch")]
    public async Task ARepositoryWhoseCheckWasOk_NeedsNoNewCheck()
    {
        var window = await OpenedAsync();
        await window.SwitchRepositoryAsync(B);
        var checks = _h.Sforge.Checked.Count;

        await window.SwitchRepositoryAsync(A);
        await window.SwitchRepositoryAsync(B);

        Assert.Equal(checks, _h.Sforge.Checked.Count);
        Assert.Equal(B, window.RepositoryPath);
        Assert.True(window.IsShellVisible);
    }

    [Fact]
    [Trait("AC", "groups.switch")]
    public async Task ARepositoryThatIsNotReady_ShowsItsCheck_AndBackReturnsToTheOneBefore()
    {
        _h.Sforge.Then(Doctor.Fresh(B, "setup"));
        var window = await OpenedAsync();

        await window.SwitchRepositoryAsync(B);

        var check = Assert.IsType<EnvironmentCheckViewModel>(window.Page);
        Assert.Equal(B, check.Folder);
        check.BackCommand.Execute(null);
        Assert.True(window.IsShellVisible);
        Assert.Equal((A, "g1"), (window.RepositoryPath, window.Group?.Id));
        Assert.Equal(A, _h.Hub.State.RepositoryPath);
    }

    [Fact]
    [Trait("AC", "groups.switch")]
    public async Task TheRepoMenuAndThePlaces_FollowTheGroupsOrder()
    {
        var window = await OpenedAsync();

        var menu = window.RepoMenu!;
        Assert.Equal("專案組 · sforge", menu.GroupText);
        Assert.Equal([(A, true, "Ctrl+1"), (B, false, "Ctrl+2"), (C, false, "Ctrl+3")], menu.Repositories.Select(r => (r.Path, r.IsCurrent, r.Shortcut)));
        menu.Repositories[2].OpenCommand.Execute(null);
        Assert.Equal(C, window.RepositoryPath);
        Assert.Equal(C, window.RepoMenu!.Repositories.Single(r => r.IsCurrent).Path);

        await window.SwitchToPlaceCommand.ExecuteAsync(2);
        Assert.Equal(B, window.RepositoryPath);
        await window.SwitchToPlaceCommand.ExecuteAsync(9);
        Assert.Equal(B, window.RepositoryPath);
    }

    [Fact]
    [Trait("AC", "groups.restart")]
    public async Task ARestart_ReturnsToTheGroupAndItsRepository()
    {
        var window = await OpenedAsync();
        await window.SwitchRepositoryAsync(B);

        await window.RequestRestartAsync();

        Assert.Equal(["--data-dir", GroupHarness.Data, "--repo", B, "--group", "g1"], Assert.Single(_h.Relauncher.Launches));
    }

    [Theory]
    [InlineData("g1", "g1")]
    [InlineData("deleted", null)]
    [Trait("AC", "groups.restart")]
    public async Task TheGroupOption_OpensTheGroupAtTheRepository(string group, string? expected)
    {
        var window = _h.Window(group, B);

        await window.StartAsync();

        Assert.Equal((B, expected), (window.RepositoryPath, window.Group?.Id));
    }

    [Fact]
    [Trait("AC", "overview.open-item")]
    public async Task ARowOfAnotherRepository_SwitchesThere_ThenShowsTheItem()
    {
        await OpenedAsync();
        _h.Read(B, [GroupHarness.Ws(B, "b1")], [GroupHarness.Asks("b1", 1)]);

        Assert.Single(_h.Overview.Waiting).OpenCommand.Execute(null);

        Assert.Equal(B, _h.Hub.State.RepositoryPath);
        Assert.Equal([new InboxTarget(B, InboxSectionKey.Decide, "b1", null)], _h.Targets.Shown);

        Assert.Single(_h.Overview.Workspaces).OpenCommand.Execute(null);
        Assert.Equal(new WorkspaceTarget(B, "b1"), _h.Targets.Shown[^1]);
    }

    [Fact]
    [Trait("AC", "overview.open-item")]
    public async Task ACard_SwitchesOnly_AndOneThatCannotBeReadOpensWhatRepairsIt()
    {
        _h.Sforge.Then(Doctor.AllOk(B)).Then(Doctor.Fresh(C, "setup"));
        var window = await OpenedAsync();

        _h.Overview.Repositories.Single(r => r.Path == B).OpenCommand.Execute(null);
        Assert.Equal((B, "NavOverview"), (window.RepositoryPath, _h.Shell.SelectedNavigationItem?.AutomationId));
        Assert.Empty(_h.Targets.Shown);

        _h.Files.Files.Remove(C + @"\.sforge.json");
        _h.Read(C, [], error: "not set up");
        _h.Overview.Repositories.Single(r => r.Path == C).OpenCommand.Execute(null);
        Assert.Equal(C, Assert.IsType<EnvironmentCheckViewModel>(window.Page).Folder);
        ((EnvironmentCheckViewModel)window.Page!).BackCommand.Execute(null);

        _h.Files.Directories.Remove(C);
        _h.Read(C, [], error: "gone");
        _h.Overview.Repositories.Single(r => r.Path == C).OpenCommand.Execute(null);
        Assert.IsType<GroupEditorViewModel>(window.Page);
    }

    [Fact]
    [Trait("AC", "groups.edit")]
    public async Task EditingTheOpenGroup_KeepsTheRepository_UnlessItLeftTheGroup()
    {
        var window = await OpenedAsync();
        window.RepoMenu!.EditGroupCommand.Execute(null);
        var editor = Assert.IsType<GroupEditorViewModel>(window.Page);
        editor.Repositories.Single(r => r.Path == C).RemoveCommand.Execute(null);
        editor.SaveCommand.Execute(null);

        Assert.True(window.IsShellVisible);
        Assert.Equal(A, window.RepositoryPath);
        Assert.Equal([A, B], window.Group!.Folders);
        Assert.Equal([A, B], window.RepoMenu!.Repositories.Select(r => r.Path));

        window.RepoMenu.EditGroupCommand.Execute(null);
        editor = (GroupEditorViewModel)window.Page!;
        editor.DeleteCommand.Execute(null);
        editor.ConfirmDeleteCommand.Execute(null);

        // The repository stays open on its own.
        Assert.Null(window.Group);
        Assert.Equal((A, true), (window.RepositoryPath, window.IsShellVisible));
        Assert.DoesNotContain("NavOverview", Rail);
    }
}
