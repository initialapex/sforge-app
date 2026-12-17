namespace Sforge.App.Core.Tests;

/// <summary>The arguments "restart now" starts the app with (locale-setting, restart-locale and restart-target).</summary>
public sealed class RestartArgumentsTests
{
    private const string Profile = @"C:\Users\dev";

    private static readonly AppOptions Options = AppOptions.Parse(
        ["--data-dir", @"C:\data", "--locale", "en", "--sforge", @"C:\tools\sforge.exe", "--repo", @"C:\work\r", "--claude-args", "--setting-sources project --bare"],
        Profile);

    [Fact]
    [Trait("AC", "language.restart")]
    public void InTheApp_KeepsTheOptions_DropsLocale_AndOpensTheCurrentFolder()
    {
        var arguments = RestartArguments.For(Options, @"C:\work\r2");

        Assert.DoesNotContain("--locale", arguments);
        var again = AppOptions.Parse(arguments, Profile);
        Assert.Equal(@"C:\data", again.DataRoot);
        Assert.Null(again.Locale);
        Assert.Equal(@"C:\tools\sforge.exe", again.Sforge);
        Assert.Equal(@"C:\work\r2", again.Repo);
        Assert.Equal(["--setting-sources", "project", "--bare"], again.ClaudeArguments);
    }

    [Fact]
    [Trait("AC", "language.restart")]
    public void OnTheStartScreen_OpensNoFolder()
    {
        var again = AppOptions.Parse(RestartArguments.For(Options, null), Profile);

        Assert.Null(again.Repo);
        Assert.Null(again.Locale);
        Assert.Equal(@"C:\data", again.DataRoot);
    }

    [Fact]
    [Trait("AC", "language.restart")]
    public void WithoutOptions_StartsTheSameWay()
    {
        var plain = AppOptions.Parse([], Profile);

        var again = AppOptions.Parse(RestartArguments.For(plain, null), Profile);

        Assert.Equal(plain.DataRoot, again.DataRoot);
        Assert.Null(again.Sforge);
        Assert.Null(again.Repo);
        Assert.Empty(again.ClaudeArguments);
    }
}
