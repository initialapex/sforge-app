using System.Windows;
using Sforge.App.Views.QuickNotes;

namespace Sforge.App.Services.Ui;

/// <summary>Asks Windows which window is in front.</summary>
public sealed class WindowForeground : IWindowForeground
{
    public bool IsForeground => Application.Current?.MainWindow is { IsVisible: true } window && QuickNoteNative.ForegroundWindow() == window.Handle();
}
