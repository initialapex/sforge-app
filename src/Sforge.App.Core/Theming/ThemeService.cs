using Sforge.App.Core.Bridge;

namespace Sforge.App.Core.Theming;

/// <summary>
/// Follows the Windows light/dark setting: applies it to the app at start and whenever Windows changes,
/// and tells every attached web page with a <c>theme</c> message.
/// </summary>
public sealed class ThemeService : IDisposable
{
    private readonly IWindowsThemeSource _windows;
    private readonly IThemeApplier _applier;
    private readonly List<IWebBridge> _pages = [];
    private bool _started;

    public ThemeService(IWindowsThemeSource windows, IThemeApplier applier)
    {
        _windows = windows;
        _applier = applier;
        Current = FromWindows();
    }

    public AppTheme Current { get; private set; }

    /// <summary>Applies the Windows theme now and starts following its changes.</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        Current = FromWindows();
        _applier.Apply(Current);
        _windows.Changed += OnWindowsChanged;
    }

    /// <summary>Sends every later theme change to this page.</summary>
    public void Attach(IWebBridge page)
    {
        if (!_pages.Contains(page))
        {
            _pages.Add(page);
        }
    }

    public void Dispose() => _windows.Changed -= OnWindowsChanged;

    private AppTheme FromWindows() => _windows.AppsUseLightTheme ? AppTheme.Light : AppTheme.Dark;

    private void OnWindowsChanged(object? sender, EventArgs e)
    {
        var theme = FromWindows();
        if (theme == Current)
        {
            return;
        }

        Current = theme;
        _applier.Apply(theme);
        foreach (var page in _pages)
        {
            page.Post(new ThemeMessage(theme));
        }
    }
}
