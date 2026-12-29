using System.ComponentModel;
using System.Windows;
using System.Windows.Shell;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>Shows the count of what waits on the taskbar button of the main window (count-always-shown decision).</summary>
internal sealed class TaskbarCount
{
    // An overlay is a small icon; Windows scales one picture down for the display.
    private const int Side = 32;

    private readonly TaskbarItemInfo _item = new();
    private readonly WaitingCount _count;

    private TaskbarCount(Window window, WaitingCount count)
    {
        _count = count;
        window.TaskbarItemInfo = _item;
        count.PropertyChanged += OnChanged;
        Update();
    }

    public static TaskbarCount Attach(Window window, WaitingCount count) => new(window, count);

    /// <summary>Draws the number again in the colors of the current palette.</summary>
    public void Update()
    {
        _item.Overlay = _count.Badge is { } badge ? CountBadge.Alone(Side, badge) : null;

        // Screen readers say it for the overlay, which is a picture only.
        _item.Description = _count.Count > 0 ? _count.ToolTipText : string.Empty;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Update();
}
