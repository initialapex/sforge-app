using Sforge.App.Core.Bridge;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Core.Theming;

namespace Sforge.App.Core.Tests.Theming;

public class ThemeServiceTests
{
    private readonly FakeThemeApplier _applier = new();

    [Fact]
    [Trait("AC", "theme.follow-windows")]
    public void Start_WindowsLight_AppliesLight()
    {
        using var service = new ThemeService(new FakeWindowsThemeSource(appsUseLightTheme: true), _applier);

        service.Start();

        Assert.Equal(AppTheme.Light, service.Current);
        Assert.Equal([AppTheme.Light], _applier.Applied);
    }

    [Fact]
    [Trait("AC", "theme.follow-windows")]
    public void Start_WindowsDark_AppliesDark()
    {
        using var service = new ThemeService(new FakeWindowsThemeSource(appsUseLightTheme: false), _applier);

        service.Start();

        Assert.Equal(AppTheme.Dark, service.Current);
        Assert.Equal([AppTheme.Dark], _applier.Applied);
    }

    [Fact]
    [Trait("AC", "theme.follow-windows")]
    public void WindowsChanges_AppSwitches_AndPageReceivesThemeMessage()
    {
        var windows = new FakeWindowsThemeSource(appsUseLightTheme: true);
        var page = new FakeWebBridge();
        using var service = new ThemeService(windows, _applier);
        service.Start();
        service.Attach(page);

        windows.Switch(appsUseLightTheme: false);

        Assert.Equal(AppTheme.Dark, service.Current);
        Assert.Equal([AppTheme.Light, AppTheme.Dark], _applier.Applied);
        Assert.Equal([new ThemeMessage(AppTheme.Dark)], page.Posted);
    }

    [Fact]
    [Trait("AC", "theme.follow-windows")]
    public void WindowsChangesBack_PageReceivesLight()
    {
        var windows = new FakeWindowsThemeSource(appsUseLightTheme: false);
        var page = new FakeWebBridge();
        using var service = new ThemeService(windows, _applier);
        service.Start();
        service.Attach(page);

        windows.Switch(appsUseLightTheme: true);

        Assert.Equal(AppTheme.Light, service.Current);
        Assert.Equal([new ThemeMessage(AppTheme.Light)], page.Posted);
    }

    [Fact]
    public void WindowsReportsSameTheme_NothingIsSent()
    {
        var windows = new FakeWindowsThemeSource(appsUseLightTheme: true);
        var page = new FakeWebBridge();
        using var service = new ThemeService(windows, _applier);
        service.Start();
        service.Attach(page);

        windows.Switch(appsUseLightTheme: true);

        Assert.Equal([AppTheme.Light], _applier.Applied);
        Assert.Empty(page.Posted);
    }
}
