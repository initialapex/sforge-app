using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Sforge.App.Services;
using Sforge.App.ViewModels;

namespace Sforge.App.Views.QuickNotes;

/// <summary>The tray icon with its menu and the count of what waits; its Windows notices are the app's <see cref="ITrayNotices"/>.</summary>
public partial class TrayIcon : TaskbarIcon, ITrayNotices
{
    /// <summary>The brand icon in all its sizes.</summary>
    public static readonly Uri BrandIcon = new("pack://application:,,,/sforge-app;component/Assets/sforge.ico");

    private static readonly DependencyProperty BadgeProperty = DependencyProperty.Register(
        nameof(Badge), typeof(string), typeof(TrayIcon), new PropertyMetadata(null, (d, _) => ((TrayIcon)d).Redraw()));

    public TrayIcon()
    {
        InitializeComponent();

        // Not IconSource: H.NotifyIcon divides the icon size by the display scale, so at 200 % it would load the
        // 16 px image and Windows would enlarge it.
        Icon = LoadBrandIcon(QuickNoteNative.SmallIconPixels);
        SetBinding(BadgeProperty, nameof(TrayViewModel.Badge));
    }

    /// <summary>The number on the icon; null shows the brand icon alone.</summary>
    public string? Badge => (string?)GetValue(BadgeProperty);

    /// <summary>Draws the icon again: another number, or the colors of another theme.</summary>
    public void Redraw()
    {
        var before = Icon;
        Icon = LoadCountIcon(QuickNoteNative.SmallIconPixels, Badge);
        before?.Dispose();
    }

    /// <summary>The brand icon at <paramref name="pixels"/>, or at the next larger size that sforge.ico has.</summary>
    public static Icon LoadBrandIcon(int pixels)
    {
        // Icon(stream, size) alone takes the nearest size, also a smaller one that Windows then enlarges.
        var sizes = BitmapDecoder.Create(BrandIcon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
            .Frames.Select(f => f.PixelWidth).Order().ToList();
        var side = sizes.Find(s => s >= pixels) is var larger and > 0 ? larger : sizes[^1];

        using var stream = Application.GetResourceStream(BrandIcon).Stream;
        return new Icon(stream, side, side);
    }

    /// <summary>The brand icon of <see cref="LoadBrandIcon"/> with <paramref name="badge"/> on it; null adds nothing.</summary>
    public static Icon LoadCountIcon(int pixels, string? badge)
    {
        var brand = LoadBrandIcon(pixels);
        if (badge is null)
        {
            return brand;
        }

        using (brand)
        {
            var frame = BitmapDecoder.Create(BrandIcon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.Last(f => f.PixelWidth == brand.Width);
            return ToIcon(CountBadge.On(frame, badge));
        }
    }

    // An icon file with one PNG image: such an icon owns its handle, unlike one of Bitmap.GetHicon.
    private static Icon ToIcon(BitmapSource picture)
    {
        using var image = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        encoder.Save(image);

        using var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write((byte)picture.PixelWidth);
        writer.Write((byte)picture.PixelHeight);
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)32);
        writer.Write((int)image.Length);
        writer.Write(6 + 16);
        writer.Write(image.ToArray());
        writer.Flush();
        file.Position = 0;
        return new Icon(file);
    }

    public void Show(string text) => ShowNotification("sforge", text, NotificationIcon.Info);
}
