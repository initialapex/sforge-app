using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using Sforge.App.Views.QuickNotes;

namespace Sforge.App.Tests.Brand;

/// <summary>
/// The tray shows the brand tile of sforge.ico, taken at the size Windows draws there or the next larger one, so
/// Windows never enlarges a smaller image.
/// </summary>
public sealed class TrayIconTests
{
    private const string IconFile = "pack://application:,,,/sforge-app;component/Assets/sforge.ico";
    private const int SM_CXSMICON = 49;
    private static readonly int[] Sizes = [16, 24, 32, 48, 64, 256];

    [Theory]
    [Trait("AC", "brand.tray-icon")]
    [InlineData(16, 16)]
    [InlineData(20, 24)]
    [InlineData(24, 24)]
    [InlineData(28, 32)]
    [InlineData(32, 32)]
    [InlineData(40, 48)]
    [InlineData(48, 48)]
    public void BrandIcon_IsTheRequestedSizeOrTheNextLarger(int requested, int expected) => AppResources.Run(() =>
    {
        using var icon = TrayIcon.LoadBrandIcon(requested);

        AssertBrandTile(expected, icon);
    });

    [Fact]
    [Trait("AC", "brand.tray-icon")]
    public void TrayIcon_ShowsTheBrandTileForTheSystemsSmallIconSize() => AppResources.Run(() =>
    {
        var small = GetSystemMetrics(SM_CXSMICON);

        using var tray = new TrayIcon();

        Assert.NotNull(tray.Icon);
        AssertBrandTile(Sizes.First(s => s >= small), tray.Icon);
    });

    [Fact]
    [Trait("AC", "waiting-notice.live-two-folders")]
    public void EachDataFolder_HasAnIconOfItsOwn()
    {
        Assert.Equal(TrayIcon.IdOf(@"C:\one"), TrayIcon.IdOf(@"c:\ONE"));
        Assert.NotEqual(TrayIcon.IdOf(@"C:\one"), TrayIcon.IdOf(@"C:\two"));
    }

    private static void AssertBrandTile(int side, Icon actual)
    {
        using var stream = Application.GetResourceStream(new Uri(IconFile)).Stream;
        using var expected = new Icon(stream, side, side);
        Assert.Equal(new System.Drawing.Size(side, side), expected.Size);
        Assert.Equal(expected.Size, actual.Size);
        Assert.Equal(Pixels(expected), Pixels(actual));
    }

    private static int[] Pixels(Icon icon)
    {
        using var bitmap = icon.ToBitmap();
        return [.. from y in Enumerable.Range(0, bitmap.Height)
                   from x in Enumerable.Range(0, bitmap.Width)
                   select bitmap.GetPixel(x, y).ToArgb()];
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
