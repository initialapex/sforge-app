using System.Drawing;
using Sforge.App.Views.QuickNotes;

namespace Sforge.App.Tests.Brand;

/// <summary>The tray icon with the count on it.</summary>
public sealed class CountIconTests
{
    [Theory]
    [Trait("AC", "waiting-count.tray-icon")]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    public void EachCount_HasItsOwnPicture_AndNoneIsTheBrandIcon(int pixels) => AppResources.Run(() =>
    {
        var brand = PixelsOf(TrayIcon.LoadBrandIcon(pixels));

        Assert.Equal(brand, PixelsOf(TrayIcon.LoadCountIcon(pixels, null)));
        string[] badges = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "9+"];
        var pictures = badges.Select(b => PixelsOf(TrayIcon.LoadCountIcon(pixels, b))).Prepend(brand).ToList();
        Assert.All(pictures, p => Assert.Equal(brand.Length, p.Length));
        Assert.Equal(pictures.Count, pictures.Select(p => string.Join(',', p)).Distinct().Count());
    });

    private static int[] PixelsOf(Icon icon)
    {
        using (icon)
        using (var bitmap = icon.ToBitmap())
        {
            return [.. from y in Enumerable.Range(0, bitmap.Height)
                       from x in Enumerable.Range(0, bitmap.Width)
                       select bitmap.GetPixel(x, y).ToArgb()];
        }
    }
}
