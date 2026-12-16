using System.ComponentModel;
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

/// <summary>The default browser, through the shell.</summary>
public sealed class LinkOpener : ILinkOpener
{
    public bool Open(string url)
    {
        // The address comes from an agent's text: the shell would also run a file or another program's scheme.
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        try
        {
            using var _ = Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Win32Exception)
        {
            // No browser is registered for the address.
            return false;
        }
    }
}

/// <summary>The main window's Snackbar: its message queue is shared with MainWindow, which binds it.</summary>
public sealed class NotificationService(SnackbarMessageQueue queue) : INotificationService
{
    // Long enough to reach the action button after reading the message.
    private static readonly TimeSpan ActionDuration = TimeSpan.FromSeconds(8);

    public void Show(string message) => OnUiThread(() => queue.Enqueue(message));

    public void Show(string message, string actionLabel, Action action) =>
        OnUiThread(() => queue.Enqueue(message, actionLabel, _ => action(), null, false, false, ActionDuration));

    // The queue is shown by the Snackbar on the UI thread; enqueue there.
    private static void OnUiThread(Action enqueue)
    {
        var dispatcher = Application.Current.Dispatcher;
        if (dispatcher.CheckAccess())
        {
            enqueue();
        }
        else
        {
            dispatcher.BeginInvoke(enqueue);
        }
    }
}

/// <summary>The Windows clipboard.</summary>
public sealed class ClipboardService : IClipboardService
{
    public bool TrySetText(string text)
    {
        try
        {
            // One call: WPF itself retries for about a second while another program holds the clipboard.
            Clipboard.SetDataObject(text, copy: true);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}
