using System.Drawing;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Sforge.App.Services;

namespace Sforge.App.Views.QuickNotes;

/// <summary>The tray icon with its menu; its Windows notices are the app's <see cref="ITrayNotices"/>.</summary>
public partial class TrayIcon : TaskbarIcon, ITrayNotices
{
    public TrayIcon()
    {
        InitializeComponent();
    }

    /// <summary>The brand icon at <paramref name="pixels"/>, or at the next larger size that sforge.ico has.</summary>
    public static Icon LoadBrandIcon(int pixels) => throw new NotImplementedException();

    public void Show(string text) => ShowNotification("sforge", text, NotificationIcon.Info);
}
