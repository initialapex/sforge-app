using System.Windows;
using Sforge.App.Views.Tray;

namespace Sforge.App.Services.Ui;

/// <summary>Asks Windows which window is in front.</summary>
public sealed class WindowForeground : IWindowForeground
{
    public bool IsForeground => Application.Current?.MainWindow is { IsVisible: true } window && WindowNative.ForegroundWindow() == window.Handle();
}
