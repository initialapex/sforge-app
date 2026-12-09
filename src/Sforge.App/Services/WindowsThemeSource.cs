using System.Windows.Threading;
using Microsoft.Win32;
using Sforge.App.Core.Theming;

namespace Sforge.App.Services;

/// <summary>Reads the Windows app mode from the registry and reports its changes on the UI thread.</summary>
public sealed class WindowsThemeSource : IWindowsThemeSource, IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    // Created on the UI thread by the composition root.
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    public WindowsThemeSource()
    {
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public event EventHandler? Changed;

    public bool AppsUseLightTheme
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);

            // A missing value means the Windows default, which is light.
            return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
        }
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;

    // Windows reports the app mode switch as a General preference change; every change is passed on, and
    // ThemeService ignores the ones that leave the theme as it is.
    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) =>
        _dispatcher.InvokeAsync(() => Changed?.Invoke(this, EventArgs.Empty));
}
