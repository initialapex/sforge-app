using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Sforge.App.Services;
using Sforge.App.Services.Web;

namespace Sforge.App.Views.Web;

/// <summary>
/// MockupView of the 草圖 tab (mockup-host): the mockup HTML file of <see cref="Path"/> in an embedded WebView2, live
/// and interactive. Its folder is served as https://sforge-mockup.invalid/, so the page's own relative files load;
/// the page cannot navigate away or open windows. While it is shown, <see cref="MockupCapture"/> captures it.
/// </summary>
public sealed class MockupWebView : ContentControl
{
    /// <summary>The virtual host the mockup's folder is served from.</summary>
    public const string Host = "sforge-mockup.invalid";

    public static readonly DependencyProperty PathProperty =
        DependencyProperty.Register(nameof(Path), typeof(string), typeof(MockupWebView), new PropertyMetadata(null, (d, _) => ((MockupWebView)d).Show()));

    // The page the content was made for (its file and last write), its control once the browser runs, and whether it has loaded.
    private (string Path, DateTime Written)? _page;
    private WebView2CompositionControl? _started;
    private bool _loaded;

    public MockupWebView()
    {
        Focusable = false;
        // The composition control throws in its SizeChanged, which ends the app, when a side is less than one pixel. The
        // content above the view can take all of a low window; the view is then cut to nothing, but keeps a size.
        MinWidth = MinHeight = 2;
        Loaded += (_, _) => Show();
        Unloaded += OnUnloaded;
    }

    /// <summary>The full path of the mockup HTML file; null shows nothing.</summary>
    public string? Path
    {
        get => (string?)GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    /// <summary>What the view shows now as a PNG in physical pixels, with the display scale; null before a page has loaded.</summary>
    public async Task<MockupShot?> CaptureAsync()
    {
        if (!_loaded || Content is not IWebView2 { CoreWebView2: { } core })
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream();
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
            var png = stream.ToArray();
            var frame = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            return new MockupShot(png, frame.PixelWidth, frame.PixelHeight, VisualTreeHelper.GetDpi(this).DpiScaleX);
        }
        catch (Exception ex) when (ex is COMException or IOException or NotSupportedException or InvalidOperationException or FileFormatException)
        {
            return null;
        }
    }

    // A page that leaves the window gives its browser back; showing it again starts a new one.
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        MockupCapture.Forget(this);
        Replace(null);
        _page = null;
    }

    // Every page gets a control of its own: one that navigates keeps the last frame of the old page on screen until the new
    // page paints, so the review bar could name a version that is not the one shown. While a sketch is open the path is
    // null and the page stays, hidden: coming back to the same version finds it as it was left.
    private async void Show()
    {
        if (!IsLoaded || Path is not { } path)
        {
            return;
        }

        MockupCapture.Remember(this);
        var page = (path, File.GetLastWriteTimeUtc(path));
        if (_page == page)
        {
            return;
        }

        // The composition control, unlike the HWND one, lets the main window's Snackbar show over the mockup.
        var element = new WebView2CompositionControl();
        AutomationProperties.SetAutomationId(element, AutomationProperties.GetAutomationId(this));
        Replace(element);
        _page = page;
        try
        {
            await element.EnsureCoreWebView2Async(await WebViewEnvironment.GetAsync());
            if (!ReferenceEquals(Content, element))
            {
                // Another page took its place while the browser started.
                element.Dispose();
                return;
            }

            _started = element;
            var core = element.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.NavigationStarting += (_, args) => args.Cancel = !IsMockupOrigin(args.Uri);
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.NavigationCompleted += (_, args) =>
            {
                if (ReferenceEquals(Content, element))
                {
                    _loaded = args.IsSuccess;
                }
            };
            core.SetVirtualHostNameToFolderMapping(Host, System.IO.Path.GetDirectoryName(path)!, CoreWebView2HostResourceAccessKind.Allow);
            core.Navigate("https://" + Host + "/" + Uri.EscapeDataString(System.IO.Path.GetFileName(path)));
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            if (ReferenceEquals(Content, element))
            {
                Replace(new TextBlock { Text = ex.Message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24) });
                _page = null;
            }

            element.Dispose();
        }
    }

    // A control whose browser still starts is disposed by Show once it has started.
    private void Replace(FrameworkElement? content)
    {
        var old = _started;
        _started = null;
        _loaded = false;
        Content = content;
        old?.Dispose();
    }

    // The host itself has no automation peer; this one gives UI tools MockupView with the page under it.
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
        new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this);

    private static bool IsMockupOrigin(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var parsed)
        && (parsed.Scheme == "about" || (parsed.Scheme == Uri.UriSchemeHttps && string.Equals(parsed.Host, Host, StringComparison.OrdinalIgnoreCase)));
}

/// <summary>
/// <see cref="IMockupCapture"/> on the MockupView that is on screen: 畫圖回饋 takes exactly what the developer sees
/// (mockup-host, capture-scale).
/// </summary>
public sealed class MockupCapture : IMockupCapture
{
    // The mockup view on screen; there is at most one, on the 草圖 tab of the one detail page.
    private static WeakReference<MockupWebView>? _shown;

    public Task<MockupShot?> CaptureAsync() =>
        _shown?.TryGetTarget(out var view) == true && view.IsVisible ? view.CaptureAsync() : Task.FromResult<MockupShot?>(null);

    internal static void Remember(MockupWebView view) => _shown = new WeakReference<MockupWebView>(view);

    internal static void Forget(MockupWebView view)
    {
        if (_shown?.TryGetTarget(out var shown) == true && ReferenceEquals(shown, view))
        {
            _shown = null;
        }
    }
}
