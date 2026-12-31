using System.Windows;
using Sforge.App.ViewModels;

namespace Sforge.App.Views.Tray;

/// <summary>Shows the tray icon as long as the app runs, and the main window when the icon or its menu asks for it.</summary>
public sealed class TrayEntry : IDisposable
{
    private readonly TrayIcon _icon;

    public TrayEntry(TrayViewModel tray, TrayIcon icon, Window main)
    {
        ArgumentNullException.ThrowIfNull(tray);
        ArgumentNullException.ThrowIfNull(icon);
        _icon = icon;
        _icon.DataContext = tray;
        _icon.ForceCreate(enablesEfficiencyMode: false);
        tray.OpenRequested += (_, _) => ShowWindow(main);
    }

    /// <summary>Shows, restores, and activates the main window (tray click, 開啟 sforge, 結束 that asks).</summary>
    public static void ShowWindow(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            SystemCommands.RestoreWindow(window);
        }

        WindowNative.ForceForeground(window.Handle());
        window.Activate();
    }

    public void Dispose()
    {
        // The count may still change while the app ends; the icon that is gone must not follow it.
        _icon.DataContext = null;
        _icon.Dispose();
    }
}
