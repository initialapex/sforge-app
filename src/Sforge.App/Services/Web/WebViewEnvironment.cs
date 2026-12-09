using System.IO;
using Microsoft.Web.WebView2.Core;

namespace Sforge.App.Services.Web;

/// <summary>The one WebView2 environment of the app, shared by every web view.</summary>
public static class WebViewEnvironment
{
    private static Task<CoreWebView2Environment>? _environment;

    /// <summary>
    /// The WebView2 user data folder: <see cref="Sforge.App.Core.AppOptions.WebView2Folder"/>, under
    /// %USERPROFILE%\.sforge\app unless <c>--data-dir</c> moves it (install rules do not allow %LOCALAPPDATA%).
    /// </summary>
    public static string? UserDataFolder { get; private set; }

    /// <summary>Sets the user data folder; called once by the composition root before any web view loads.</summary>
    public static void Configure(string userDataFolder) => UserDataFolder = userDataFolder;

    /// <summary>The output folder that holds the web pages (src/Sforge.App.Web, copied at build).</summary>
    public static string WebFolder { get; } = Path.Combine(AppContext.BaseDirectory, "web");

    // Called on the UI thread only, so the lazy start needs no lock.
    public static Task<CoreWebView2Environment> GetAsync() =>
        _environment ??= CoreWebView2Environment.CreateAsync(browserExecutableFolder: null, userDataFolder: UserDataFolder
            ?? throw new InvalidOperationException("WebViewEnvironment.Configure was not called."));
}
