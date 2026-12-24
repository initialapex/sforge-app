using Sforge.App.Core.Instance;

namespace Sforge.App.Core.Tests.Instance;

public sealed class AppVersionTests
{
    [Theory]
    [InlineData("0.9.0", "0.10.0")]
    [InlineData("0.6.0", "0.6.0-5-g1a2b3c4-dirty")]
    [InlineData("0.6.0-9-g1a2b3c4", "0.6.0-10-g1a2b3c4")]
    [InlineData("0.7.0-alpha.10", "0.7.0-beta.1")]
    [InlineData("0.7.0-rc.2", "0.7.0")]
    [InlineData("0.7.0-beta.2", "0.7.0-beta.10")]
    [InlineData("nonsense", "0.0.0")]
    public void Compare_KnowsTheOlderOne(string older, string newer)
    {
        Assert.True(AppVersion.Compare(older, newer) < 0);
        Assert.True(AppVersion.Compare(newer, older) > 0);
    }

    [Theory]
    [InlineData("0.6.0", "0.6.0+abc")]
    [InlineData("0.6.0-dirty", "0.6.0")]
    public void Compare_TakesTheSameVersionAsEqual(string a, string b) => Assert.Equal(0, AppVersion.Compare(a, b));

    [Fact]
    public void Of_ReadsWhatTheBuildWrote() => Assert.Matches(@"^\d+\.\d+\.\d+", AppVersion.Of(typeof(AppVersion).Assembly));
}
