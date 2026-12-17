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

    public void Show(string text) => ShowNotification("sforge", text, NotificationIcon.Info);
}
