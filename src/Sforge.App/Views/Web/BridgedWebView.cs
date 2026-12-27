using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Sforge.App.Core.Bridge;
using Sforge.App.Services.Web;

namespace Sforge.App.Views.Web;

/// <summary>
/// Hosts one WebView2 that shows an app page from https://sforge-ui.invalid/ and hands its message channel to
/// <see cref="Client"/>. Navigation to any other origin is blocked. View-layer wiring only: the protocol runs in
/// the client (a ViewModel).
/// </summary>
public sealed class BridgedWebView : ContentControl
{
    public static readonly DependencyProperty SourceProperty =
        DependencyProperty.Register(nameof(Source), typeof(Uri), typeof(BridgedWebView), new PropertyMetadata(null, OnPartChanged));

    public static readonly DependencyProperty ClientProperty =
        DependencyProperty.Register(nameof(Client), typeof(IWebPageClient), typeof(BridgedWebView), new PropertyMetadata(null, OnPartChanged));

    /// <summary>
    /// True while something of the app stands in the page's place: a WebView2 is a window of its own, which WPF cannot draw
    /// over. The page stays loaded, and this control stays where it is.
    /// </summary>
    public static readonly DependencyProperty IsPageHiddenProperty =
        DependencyProperty.Register(nameof(IsPageHidden), typeof(bool), typeof(BridgedWebView), new PropertyMetadata(false, (d, _) => ((BridgedWebView)d).ShowOrHidePage()));

    /// <summary>For tests: gives the bridge of a page that is no browser; null in the app.</summary>
    internal static Func<BridgedWebView, IWebBridge>? PageForTests { get; set; }

    private bool _started;

    // The bridge each client was attached to last: a page that leaves the window detaches its client only when a newer
    // page (the same page shown again) has not attached it meanwhile.
    private static readonly ConditionalWeakTable<IWebPageClient, IWebBridge> Attached = [];

    // The client this page attached to, and its bridge: the binding of Client is gone by the time the page leaves.
    private (IWebPageClient Client, IWebBridge Bridge)? _attached;

    public BridgedWebView()
    {
        Focusable = false;
        Loaded += (_, _) => Start();
        Unloaded += OnUnloaded;
    }

    public Uri? Source
    {
        get => (Uri?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public IWebPageClient? Client
    {
        get => (IWebPageClient?)GetValue(ClientProperty);
        set => SetValue(ClientProperty, value);
    }

    public bool IsPageHidden
    {
        get => (bool)GetValue(IsPageHiddenProperty);
        set => SetValue(IsPageHiddenProperty, value);
    }

    private void ShowOrHidePage()
    {
        if (Content is UIElement page)
        {
            page.Visibility = IsPageHidden ? Visibility.Hidden : Visibility.Visible;
        }
    }

    // A page that leaves the window (another page of the rail) gives its browser back; the client hears nothing until
    // the next load attaches it again.
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!_started)
        {
            return;
        }

        _started = false;
        if (_attached is var (client, bridge) && Attached.TryGetValue(client, out var latest) && ReferenceEquals(latest, bridge))
        {
            client.Attach(DetachedBridge.Instance);
            Attached.Remove(client);
        }

        _attached = null;
        var view = Content as IDisposable;
        Content = null;
        view?.Dispose();
    }

    // The one place that picks the WebView2 control: the standard HWND control. WPF cannot draw over it, so in-tree
    // overlays (DialogHost, Snackbar, drawers, adorners) stay inside the native main area and never cover a web
    // panel; popups (menus, tooltips) may. WebView2CompositionControl is the swap-in if overlays must cover it.
    private static FrameworkElement CreateWebView() => new AppWebView();

    // A page that stays in the window may get its ViewModel after it was loaded.
    private static void OnPartChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((BridgedWebView)d).Start();

    private async void Start()
    {
        if (_started || !IsLoaded || Source is not { } source || Client is not { } client)
        {
            return;
        }

        _started = true;
        if (PageForTests is { } createPage)
        {
            var page = createPage(this);
            _attached = (client, page);
            Attached.AddOrUpdate(client, page);
            client.Attach(page);
            return;
        }

        try
        {
            var element = CreateWebView();

            // The host has no automation peer of its own; UI tools find the web view by this control's id.
            AutomationProperties.SetAutomationId(element, AutomationProperties.GetAutomationId(this));
            Content = element;
            ShowOrHidePage();
            var view = (IWebView2)element;
            await view.EnsureCoreWebView2Async(await WebViewEnvironment.GetAsync());

            // Left the window while the browser started: OnUnloaded has disposed it.
            if (!ReferenceEquals(Content, element))
            {
                return;
            }

            var core = view.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsStatusBarEnabled = false;
            // App screens, not a browser: no back/forward, reload, print or find keys.
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.SetVirtualHostNameToFolderMapping(WebPages.Host, WebViewEnvironment.WebFolder, CoreWebView2HostResourceAccessKind.Deny);
            core.NavigationStarting += (_, args) => args.Cancel = !WebPages.IsAppOrigin(args.Uri);
            core.FrameNavigationStarting += (_, args) => args.Cancel = !WebPages.IsAppOrigin(args.Uri);
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.NavigationCompleted += (_, args) =>
            {
                // A navigation this control blocked ends as OperationCanceled; the page stays as it was.
                if (!args.IsSuccess && args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                {
                    client.OnLoadFailed(args.WebErrorStatus.ToString());
                }
            };

            var bridge = new WebBridge(core);
            _attached = (client, bridge);
            Attached.AddOrUpdate(client, bridge);
            client.Attach(bridge);
            core.Navigate(source.AbsoluteUri);
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            client.OnLoadFailed(ex.Message);
        }
    }
}

/// <summary>The bridge of a page that is gone: it posts nowhere and never receives.</summary>
internal sealed class DetachedBridge : IWebBridge
{
    public static readonly DetachedBridge Instance = new();

    public event EventHandler<BridgeMessage>? MessageReceived
    {
        add { }
        remove { }
    }

    public void Post(BridgeMessage message)
    {
    }
}
