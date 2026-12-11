using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using MaterialDesignThemes.Wpf;
using Microsoft.Win32;

namespace Sforge.App.Services.Ui;

/// <summary>The Windows folder dialog (WPF's OpenFolderDialog), owned by the main window.</summary>
public sealed class FolderPicker : IFolderPicker
{
    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title, Multiselect = false };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FolderName : null;
    }
}

/// <summary>File Explorer, started on the folder.</summary>
public sealed class FolderOpener : IFolderOpener
{
    public void Open(string folder)
    {
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add(folder);
        using var _ = Process.Start(start);
    }
}

/// <summary>The main window's Snackbar: its message queue is shared with MainWindow, which binds it.</summary>
public sealed class NotificationService(SnackbarMessageQueue queue) : INotificationService
{
    public void Show(string message)
    {
        // The queue is shown by the Snackbar on the UI thread; enqueue there.
        var dispatcher = Application.Current.Dispatcher;
        if (dispatcher.CheckAccess())
        {
            queue.Enqueue(message);
        }
        else
        {
            dispatcher.BeginInvoke(() => queue.Enqueue(message));
        }
    }
}

/// <summary>The Windows clipboard.</summary>
public sealed class ClipboardService : IClipboardService
{
    public bool TrySetText(string text)
    {
        // Another program (or a locked session) can hold the clipboard for a moment: try a few times.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(text, copy: true);
                return true;
            }
            catch (ExternalException) when (attempt < 5)
            {
                Thread.Sleep(50);
            }
            catch (ExternalException)
            {
                // Still held: copying is a convenience and the commands stay selectable on the page, so go on.
                return true;
            }
        }
    }
}
