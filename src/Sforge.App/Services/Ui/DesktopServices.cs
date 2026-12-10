using System.Runtime.InteropServices;
using System.Windows;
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

/// <summary>The Windows clipboard.</summary>
public sealed class ClipboardService : IClipboardService
{
    public void SetText(string text)
    {
        // Another program (or a locked session) can hold the clipboard for a moment: try a few times.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(text, copy: true);
                return;
            }
            catch (ExternalException) when (attempt < 5)
            {
                Thread.Sleep(50);
            }
            catch (ExternalException)
            {
                // Still held: copying is a convenience and the commands stay selectable on the page, so go on.
                return;
            }
        }
    }
}
