using System.ComponentModel;
using System.Diagnostics;
using System.IO;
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

/// <summary>An archived file in its default program, or a folder in File Explorer, through the shell.</summary>
public sealed class FileOpener : IFileOpener
{
    public void Open(string path)
    {
        // Only what exists on disk: the shell would otherwise try to run the text as a program or a scheme.
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return;
        }

        try
        {
            using var _ = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            // No program is registered for the file's type.
        }
    }
}

/// <summary>The main window's Snackbar: its message queue is shared with MainWindow, which binds it.</summary>
public sealed class NotificationService(SnackbarMessageQueue queue) : INotificationService
{
    // Long enough to reach the action button after reading the message.
    private static readonly TimeSpan ActionDuration = TimeSpan.FromSeconds(8);

    public void Show(string message) => OnUiThread(() => queue.Enqueue(message));

    public void Show(string message, string actionLabel, Action action) => Show(message, actionLabel, action, ActionDuration);

    public void Show(string message, string actionLabel, Action action, TimeSpan duration) =>
        OnUiThread(() => queue.Enqueue(
            message, actionLabel, _ => action(), null, promote: false, neverConsiderToBeDuplicate: false, durationOverride: duration));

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

/// <summary>
/// Shuts the app down and keeps the new run's start for App.OnExit, which calls <see cref="StartPending"/> after it has
/// stopped the claude sessions and flushed the history: the new run reads the same data folder.
/// </summary>
public sealed class AppRelauncher(Action shutdown, Func<ProcessStartInfo, IDisposable?> start) : IAppRelauncher
{
    private ProcessStartInfo? _pending;

    public AppRelauncher()
        : this(() => Application.Current.Shutdown(), Process.Start)
    {
    }

    public void Relaunch(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var next = new ProcessStartInfo(Environment.ProcessPath ?? "sforge-app.exe") { UseShellExecute = false };
        foreach (var argument in arguments)
        {
            next.ArgumentList.Add(argument);
        }

        _pending = next;
        shutdown();
    }

    /// <summary>Starts the run that <see cref="Relaunch"/> recorded, once; a start that fails is dropped (the app is exiting).</summary>
    public void StartPending()
    {
        if (Interlocked.Exchange(ref _pending, null) is not { } next)
        {
            return;
        }

        try
        {
            using var _ = start(next);
        }
        catch (Win32Exception)
        {
            // The exe is gone or cannot be started.
        }
        catch (InvalidOperationException)
        {
            // The start info names no program.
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

/// <summary>Windows' animation effects setting (SystemParameters.ClientAreaAnimation), read each time it is asked.</summary>
public sealed class MotionPreference : IMotionPreference
{
    public bool AnimationsEnabled => SystemParameters.ClientAreaAnimation;
}
