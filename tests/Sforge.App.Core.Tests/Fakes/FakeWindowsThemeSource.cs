using Sforge.App.Core.Theming;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>Stands for the Windows app mode setting; a test switches it.</summary>
public sealed class FakeWindowsThemeSource(bool appsUseLightTheme) : IWindowsThemeSource
{
    public event EventHandler? Changed;

    public bool AppsUseLightTheme { get; private set; } = appsUseLightTheme;

    public void Switch(bool appsUseLightTheme)
    {
        AppsUseLightTheme = appsUseLightTheme;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Records the themes applied to the app.</summary>
public sealed class FakeThemeApplier : IThemeApplier
{
    public List<AppTheme> Applied { get; } = [];

    public void Apply(AppTheme theme) => Applied.Add(theme);
}
