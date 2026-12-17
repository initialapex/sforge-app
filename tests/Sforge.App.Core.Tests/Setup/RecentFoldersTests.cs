using Sforge.App.Core.Setup;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Setup;

public class RecentFoldersTests
{
    private const string Data = @"C:\data";
    private readonly FakeFileSystem _files = new();

    private RecentFolders Recent => new(Data, _files);

    private string Folder(string name)
    {
        var path = @"C:\work\" + name;
        _files.Directories.Add(path);
        return path;
    }

    [Fact]
    [Trait("AC", "start.recent-list")]
    public void Add_KeepsNewestFirst_AndEachFolderOnce_IgnoringCase()
    {
        var a = Folder("a");
        var b = Folder("b");

        Recent.Add(a);
        Recent.Add(b);
        Recent.Add(a.ToUpperInvariant());

        Assert.Equal([a.ToUpperInvariant(), b], Recent.Load(), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2, Recent.Load().Count);
    }

    [Fact]
    [Trait("AC", "start.recent-list")]
    public void Add_IsKeptInRecentJsonOfTheDataFolder()
    {
        Recent.Add(Folder("a"));

        Assert.True(_files.FileExists(@"C:\data\recent.json"));
        Assert.Equal([@"C:\work\a"], new RecentFolders(Data, _files).Load());
    }

    [Fact]
    [Trait("AC", "start.recent-list")]
    public void Add_KeepsTheNewestTen()
    {
        for (var i = 0; i < 11; i++)
        {
            Recent.Add(Folder("f" + i));
        }

        var list = Recent.Load();
        Assert.Equal(RecentFolders.Limit, list.Count);
        Assert.Equal(@"C:\work\f10", list[0]);
        Assert.DoesNotContain(@"C:\work\f0", list);
    }

    [Fact]
    [Trait("AC", "start.recent-list")]
    public void Load_LeavesOutFoldersThatNoLongerExist()
    {
        var a = Folder("a");
        var b = Folder("b");
        Recent.Add(a);
        Recent.Add(b);

        _files.Directories.Remove(a);

        Assert.Equal([b], Recent.Load());
    }

    [Fact]
    [Trait("AC", "start.recent-list")]
    public void Load_WithoutAFile_OrWithABrokenOne_IsEmpty()
    {
        Assert.Empty(Recent.Load());

        _files.WriteAllText(@"C:\data\recent.json", "{ not json");

        Assert.Empty(Recent.Load());
    }
}
