namespace Sforge.App.Core.Tests;

/// <summary>A restart keeps when an agent counts as quiet, so a check with a short time survives it.</summary>
public sealed class RestartQuietAfterTests
{
    [Fact]
    public void ARestart_KeepsTheTime_AndLeavesOutTheUsualOne()
    {
        var arguments = RestartArguments.For(AppOptions.Parse(["--quiet-after", "30"], @"C:\Users\dev"), null);

        Assert.Equal(TimeSpan.FromSeconds(30), AppOptions.Parse(arguments, @"C:\Users\dev").QuietAfter);
        Assert.DoesNotContain("--quiet-after", RestartArguments.For(AppOptions.Parse([], @"C:\Users\dev"), null));
    }
}
