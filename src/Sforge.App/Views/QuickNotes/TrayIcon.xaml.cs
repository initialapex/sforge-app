using System.Drawing;
using System.Windows;
using System.Windows.Media.Imaging;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Sforge.App.Services;

namespace Sforge.App.Views.QuickNotes;

/// <summary>The tray icon with its menu; its Windows notices are the app's <see cref="ITrayNotices"/>.</summary>
public partial class TrayIcon : TaskbarIcon, ITrayNotices
{
    private static readonly Uri BrandIcon = new("pack://application:,,,/sforge-app;component/Assets/sforge.ico");

    public TrayIcon()
    {
        InitializeComponent();

        // Not IconSource: H.NotifyIcon divides the icon size by the display scale, so at 200 % it would load the
        // 16 px image and Windows would enlarge it.
        Icon = LoadBrandIcon(QuickNoteNative.SmallIconPixels);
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
    public static Icon LoadCountIcon(int pixels, string? badge) => throw new NotImplementedException();

    public void Show(string text) => ShowNotification("sforge", text, NotificationIcon.Info);
}
