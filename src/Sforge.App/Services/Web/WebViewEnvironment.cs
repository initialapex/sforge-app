using System.IO;
using Microsoft.Web.WebView2.Core;

namespace Sforge.App.Services.Web;

/// <summary>The one WebView2 environment of the app, shared by every web view.</summary>
public static class WebViewEnvironment
{
    private static Task<CoreWebView2Environment>? _environment;

    /// <summary>
    /// The WebView2 user data folder. The install rules do not allow %LOCALAPPDATA%\sforge-app, so it lives under
    /// the user's .sforge folder.
    /// </summary>
    public static string UserDataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sforge", "app", "webview2");

    /// <summary>The output folder that holds the web pages (src/Sforge.App.Web, copied at build).</summary>
    public static string WebFolder { get; } = Path.Combine(AppContext.BaseDirectory, "web");

    // Called on the UI thread only, so the lazy start needs no lock.
    public static Task<CoreWebView2Environment> GetAsync() =>
        _environment ??= CoreWebView2Environment.CreateAsync(browserExecutableFolder: null, userDataFolder: UserDataFolder);
}
