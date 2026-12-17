namespace Sforge.App.Core.Tests;

public class AppOptionsRepoTests
{
    private const string Profile = @"C:\Users\dev";

    [Fact]
    [Trait("AC", "startup.repo-option")]
    public void Parse_RepoAndSforge_HoldFullPaths()
    {
        var options = AppOptions.Parse(["--repo", @"C:\x", "--sforge", @"C:\t\sforge.exe"], Profile);

        Assert.Equal(@"C:\x", options.Repo);
        Assert.Equal(@"C:\t\sforge.exe", options.Sforge);
    }

    [Fact]
    [Trait("AC", "startup.repo-option")]
    public void Parse_RelativeRepo_BecomesAFullPath()
    {
        var options = AppOptions.Parse(["--repo", "work"], Profile);

        Assert.Equal(Path.GetFullPath("work"), options.Repo);
    }

    [Fact]
    [Trait("AC", "startup.repo-option")]
    public void Parse_WithoutThem_BothAreNull()
    {
        var options = AppOptions.Parse(["--locale", "en"], Profile);

        Assert.Null(options.Repo);
        Assert.Null(options.Sforge);
    }

    [Theory]
    [Trait("AC", "startup.repo-option")]
    [InlineData("--repo")]
    [InlineData("--sforge")]
    public void Parse_OptionWithoutValue_Throws(string option)
    {
        var error = Assert.Throws<ArgumentException>(() => AppOptions.Parse([option], Profile));

        Assert.Contains(option, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "startup.repo-option")]
    public void Parse_OptionFollowedByAnotherOption_Throws()
    {
        var error = Assert.Throws<ArgumentException>(() => AppOptions.Parse(["--repo", "--locale", "en"], Profile));

        Assert.Contains("--repo", error.Message, StringComparison.Ordinal);
    }
}
