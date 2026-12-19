using Sforge.App.Core.Issues;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Issues;

/// <summary>只看指派給我 per repository in issues.json (mine-only-remembered, mine-only-store).</summary>
public sealed class IssueSettingsTests
{
    private const string Data = @"C:\data";
    private const string RepoA = @"C:\work\a";
    private const string RepoB = @"C:\work\b";

    private readonly FakeFileSystem _files = new();

    [Fact]
    [Trait("AC", "issues.filters")]
    public void NothingSaved_IsOff()
    {
        Assert.False(new IssueSettings(Data, _files).LoadMineOnly(RepoA));
    }

    [Fact]
    [Trait("AC", "issues.filters")]
    public void ASavedSwitch_IsPerRepository_AndKeepsTheOthers()
    {
        var settings = new IssueSettings(Data, _files);

        settings.SaveMineOnly(RepoA, true);
        settings.SaveMineOnly(RepoB, false);

        var again = new IssueSettings(Data, _files);
        Assert.True(again.LoadMineOnly(RepoA));
        Assert.False(again.LoadMineOnly(RepoB));
        Assert.Equal(Path.Combine(Data, "issues.json"), again.FilePath);
    }

    [Fact]
    [Trait("AC", "issues.filters")]
    public void ABrokenFile_IsOff()
    {
        _files.WriteAllText(Path.Combine(Data, "issues.json"), "{ not json");

        Assert.False(new IssueSettings(Data, _files).LoadMineOnly(RepoA));
    }
}
