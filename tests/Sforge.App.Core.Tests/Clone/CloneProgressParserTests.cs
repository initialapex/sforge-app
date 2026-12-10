using Sforge.App.Core.Clone;

namespace Sforge.App.Core.Tests.Clone;

public class CloneProgressParserTests
{
    [Theory]
    [Trait("AC", "clone.progress-parse")]
    [InlineData(@"Cloning into 'C:\Work\x'...")]
    [InlineData("remote: Enumerating objects: 297, done.        ")]
    [InlineData("remote: Counting objects:  10% (30/297)        ")]
    [InlineData("remote: Compressing objects: 100% (180/180), done.        ")]
    public void BeforeObjectsArrive_IsConnecting(string line)
    {
        var progress = CloneProgressParser.Parse(line);

        Assert.NotNull(progress);
        Assert.Equal(ClonePhase.Connecting, progress.Phase);
    }

    [Fact]
    [Trait("AC", "clone.progress-parse")]
    public void ReceivingObjects_GivesPercentAndCounts()
    {
        var progress = CloneProgressParser.Parse("Receiving objects:  45% (134/297)");

        Assert.Equal(new CloneProgress(ClonePhase.Receiving, 45, 134, 297), progress);
    }

    [Fact]
    [Trait("AC", "clone.progress-parse")]
    public void ReceivingObjects_Done_IsHundredPercent()
    {
        var progress = CloneProgressParser.Parse("Receiving objects: 100% (297/297), 126.52 KiB | 852.00 KiB/s, done.");

        Assert.Equal(new CloneProgress(ClonePhase.Receiving, 100, 297, 297), progress);
    }

    [Theory]
    [Trait("AC", "clone.progress-parse")]
    [InlineData("Resolving deltas:  12% (14/109)")]
    [InlineData("Resolving deltas: 100% (109/109), done.")]
    [InlineData("Updating files:  50% (1/2)")]
    public void AfterTheDownload_IsCheckingOut(string line)
    {
        var progress = CloneProgressParser.Parse(line);

        Assert.NotNull(progress);
        Assert.Equal(ClonePhase.CheckingOut, progress.Phase);
    }

    [Theory]
    [Trait("AC", "clone.progress-parse")]
    [InlineData("")]
    [InlineData("warning: You appear to have cloned an empty repository.")]
    public void OtherLines_TellNothing(string line) => Assert.Null(CloneProgressParser.Parse(line));
}
