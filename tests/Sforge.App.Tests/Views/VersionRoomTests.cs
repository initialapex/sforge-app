using Sforge.App.Views.Chrome;

namespace Sforge.App.Tests.Views;

public sealed class VersionRoomTests
{
    private const double Gap = 8;

    [Theory]
    [Trait("AC", "titlebar.version-room")]
    // Enough room, also to the last DIP: both keep their widths.
    [InlineData(500, 170, 100, 170, 100)]
    [InlineData(278, 170, 100, 170, 100)]
    // The version alone gives way, down to 64.
    [InlineData(248, 170, 100, 140, 100)]
    [InlineData(172, 170, 100, 64, 100)]
    // Then the name does, down to 40.
    [InlineData(152, 170, 100, 64, 80)]
    [InlineData(112, 170, 100, 64, 40)]
    // A version that is shorter than 64 is never cut.
    [InlineData(100, 30, 100, 30, 62)]
    [InlineData(78, 30, 100, 30, 40)]
    // The name would keep less than 40: the version goes, and its gap with it.
    [InlineData(111, 170, 100, 0, 100)]
    [InlineData(90, 170, 100, 0, 90)]
    [InlineData(77, 30, 100, 0, 77)]
    // A name shorter than 40 is shown whole or the version goes.
    [InlineData(102, 170, 30, 64, 30)]
    [InlineData(101, 170, 30, 0, 30)]
    public void Share_WithARepository_GivesWayInOrder(double room, double version, double name, double versionWidth, double nameWidth) =>
        Assert.Equal(new VersionWidths(versionWidth, nameWidth), VersionRoom.Share(room, version, Gap, name));

    [Theory]
    [Trait("AC", "titlebar.version-room")]
    [InlineData(500, 170, 170)]
    [InlineData(108, 170, 100)]
    public void Share_WithoutARepository_LeavesAllTheRoomToTheVersion(double room, double version, double versionWidth) =>
        Assert.Equal(new VersionWidths(versionWidth, 0), VersionRoom.Share(room, version, Gap, null));
}
