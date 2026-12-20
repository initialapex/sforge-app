using Sforge.App.Core.Groups;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The repository groups on the start screen.</summary>
public sealed class StartGroupsTests
{
    private const string Data = @"C:\data";

    private readonly FakeFileSystem _files = new();
    private readonly GroupStore _store;

    public StartGroupsTests()
    {
        _store = new GroupStore(Data, _files);
        _files.Directories.UnionWith([@"C:\work\app", @"C:\work\cli", @"C:\work\meter"]);
    }

    private async Task<StartViewModel> LoadAsync()
    {
        var sforge = new FakeSforgeService().Then(Doctor.Report(Doctor.MachineOk()));
        var start = new StartViewModel(
            new RecentFolders(Data, _files), sforge, new FakeFolderPicker(), _files, new Localizer(AppLocale.TraditionalChinese), @"C:\Users\dev", _store);
        await start.LoadAsync();
        return start;
    }

    [Fact]
    [Trait("AC", "groups.start-list")]
    public async Task TheGroups_AreListedWithTheirRepositories_AndTheMissingOnesAreMarked()
    {
        _store.Save(new RepositoryGroup("g1", "sforge", [@"C:\work\app", @"C:\work\cli"]));
        _store.Save(new RepositoryGroup("g2", "電表", [@"C:\work\meter", @"C:\work\app", @"C:\work\gone"]));

        var start = await LoadAsync();

        Assert.Equal(["sforge", "電表"], start.Groups.Select(g => g.Name));
        Assert.Equal(["app · cli", "meter · app · gone"], start.Groups.Select(g => g.RepositoriesText));
        Assert.Equal(["2 個 repo", "3 個 repo"], start.Groups.Select(g => g.CountText));
        Assert.Equal([null, "1 個資料夾找不到"], start.Groups.Select(g => g.MissingText));

        RepositoryGroup? chosen = null;
        var edits = new List<RepositoryGroup?>();
        start.GroupChosen += (_, group) => chosen = group;
        start.GroupEditRequested += (_, group) => edits.Add(group);
        start.Groups[0].OpenCommand.Execute(null);
        start.Groups[1].EditCommand.Execute(null);
        start.NewGroupCommand.Execute(null);
        Assert.Equal("g1", chosen?.Id);
        Assert.Equal(["g2", null], edits.Select(g => g?.Id));
    }

    [Fact]
    [Trait("AC", "groups.start-list")]
    public async Task WithoutAGroup_TheScreenSaysWhatGroupsAreFor()
    {
        var start = await LoadAsync();

        Assert.Empty(start.Groups);
        Assert.Contains("一次看到所有 repo 的待辦", start.GroupsEmptyText, StringComparison.Ordinal);
    }
}
