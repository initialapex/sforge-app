using System.Globalization;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sforge.App.Core;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Services;
using Sforge.App.Services.Ui;
using Sforge.App.Services.Web;
using Sforge.App.ViewModels;
using Sforge.App.Views;

namespace Sforge.App;

/// <summary>Composition root: the Generic Host creates every service, ViewModel, and the main window.</summary>
public partial class App : Application
{
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppOptions options;
        try
        {
            options = AppOptions.Parse(e.Args, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }
        catch (ArgumentException ex)
        {
            // A WinExe has no console to print to: show the bad start-up argument, then exit with code 2.
            MessageBox.Show(ex.Message, "sforge-app", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(2);
            return;
        }

        _host = BuildHost(options);
        await _host.StartAsync();

        // Apply the Windows theme before the window shows, so it does not flash in the wrong one.
        _host.Services.GetRequiredService<ThemeService>().Start();

        var window = _host.Services.GetRequiredService<MainWindow>();
        var shell = _host.Services.GetRequiredService<MainViewModel>();
        window.DataContext = shell;
        MainWindow = window;
        window.Show();
        shell.Start();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }

        base.OnExit(e);
    }

    private static IHost BuildHost(AppOptions options)
    {
        var builder = Host.CreateApplicationBuilder();

        // A desktop app has no console: log to the debugger only, not to the stdout of whoever started it.
        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();

        var services = builder.Services;
        services.AddSingleton(options);
        WebViewEnvironment.Configure(options.WebView2Folder);

        // The UI language follows the Windows display language unless --locale fixes it.
        services.AddSingleton(new Localizer(options.Locale ?? AppLocales.FromCulture(CultureInfo.CurrentUICulture)));
        services.AddSingleton<IWindowsThemeSource, WindowsThemeSource>();
        services.AddSingleton<IThemeApplier, MaterialThemeApplier>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<INavigationService, NavigationService>();

        // Shell: one instance for the application's lifetime.
        services.AddSingleton<MainWindow>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<ChatPanelViewModel>();

        // Pages: a new instance each time they are shown.
        services.AddTransient<InboxViewModel>();
        services.AddTransient<WorkspacesViewModel>();
        services.AddTransient<ChatViewModel>();

        return builder.Build();
    }
}
