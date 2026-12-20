using Sforge.App.Core.Groups;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

public sealed class GroupStoreTests
{
    private const string Data = @"C:\data";

    private readonly FakeFileSystem _files = new();

    private GroupStore Store => new(Data, _files);

    [Fact]
    [Trait("AC", "groups.store")]
    public void Save_KeepsTheGroupsInTheOrderTheyWereAdded_WithEverythingInThem()
    {
        Store.Save(new RepositoryGroup("g1", "sforge", [@"C:\w\app", @"C:\w\cli"]) { Last = @"C:\w\cli" });
        Store.Save(new RepositoryGroup("g2", "電表", [@"C:\w\meter", @"C:\w\docs"], AgentsRead: false));

        var groups = Store.Load();

        Assert.Equal(["g1", "g2"], groups.Select(g => g.Id));
        Assert.Equal(["sforge", "電表"], groups.Select(g => g.Name));
        Assert.Equal([@"C:\w\app", @"C:\w\cli"], groups[0].Folders);
        Assert.Equal((true, @"C:\w\cli"), (groups[0].AgentsRead, groups[0].Last));
        Assert.Equal((false, (string?)null), (groups[1].AgentsRead, groups[1].Last));
        Assert.True(_files.FileExists(@"C:\data\groups.json"));
    }

    [Fact]
    [Trait("AC", "groups.store")]
    public void Save_OfAKnownId_ReplacesItInItsPlace_AndDeleteLeavesTheOthers()
    {
        Store.Save(new RepositoryGroup("g1", "one", [@"C:\a", @"C:\b"]));
        Store.Save(new RepositoryGroup("g2", "two", [@"C:\a", @"C:\c"]));

        Store.Save(new RepositoryGroup("g1", "uno", [@"C:\b", @"C:\a"]));
        Assert.Equal(["uno", "two"], Store.Load().Select(g => g.Name));
        Assert.Equal([@"C:\b", @"C:\a"], Store.Load()[0].Folders);

        Store.Delete("g1");
        Store.Delete("unknown");
        Assert.Equal(["g2"], Store.Load().Select(g => g.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ broken")]
    [InlineData("[]")]
    [InlineData("""{"version":1,"groups":null}""")]
    [Trait("AC", "groups.store")]
    public void Load_WithoutAUsableFile_GivesNoGroup_AndASaveStartsOver(string? text)
    {
        if (text is not null)
        {
            _files.Files[@"C:\data\groups.json"] = text;
        }

        Assert.Empty(Store.Load());

        Store.Save(new RepositoryGroup("g1", "one", [@"C:\a", @"C:\b"]));
        Assert.Single(Store.Load());
    }

    [Fact]
    [Trait("AC", "groups.store")]
    public void AFolderThatDoesNotExist_StaysInTheGroup()
    {
        _files.Directories.Add(@"C:\a");
        Store.Save(new RepositoryGroup("g1", "one", [@"C:\a", @"C:\gone"]));

        Assert.Equal([@"C:\a", @"C:\gone"], Store.Load()[0].Folders);
    }

    [Fact]
    [Trait("AC", "groups.restart")]
    public void TheRestart_NamesTheGroupAndTheRepository()
    {
        var options = new AppOptions(Data, AppLocale.English);

        var arguments = RestartArguments.For(options, @"C:\work\a", "g1");

        Assert.Equal(["--data-dir", Data, "--repo", @"C:\work\a", "--group", "g1"], arguments);
        var parsed = AppOptions.Parse(arguments, @"C:\Users\dev");
        Assert.Equal(("g1", @"C:\work\a"), (parsed.Group, parsed.Repo));
        Assert.DoesNotContain("--group", RestartArguments.For(options, @"C:\work\a"));
        Assert.Null(AppOptions.Parse([], @"C:\Users\dev").Group);
    }
}
