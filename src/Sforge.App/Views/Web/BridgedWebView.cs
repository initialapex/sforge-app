using System.IO;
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
        DependencyProperty.Register(nameof(Source), typeof(Uri), typeof(BridgedWebView));

    public static readonly DependencyProperty ClientProperty =
        DependencyProperty.Register(nameof(Client), typeof(IWebPageClient), typeof(BridgedWebView));

    private bool _started;

    public BridgedWebView()
    {
        Focusable = false;
        Loaded += OnLoaded;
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

    // The one place that picks the WebView2 control: the standard HWND control. WPF cannot draw over it, so in-tree
    // overlays (DialogHost, Snackbar, drawers, adorners) stay inside the native main area and never cover a web
    // panel; popups (menus, tooltips) may. WebView2CompositionControl is the swap-in if overlays must cover it.
    private static FrameworkElement CreateWebView() => new WebView2();

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started || Source is not { } source || Client is not { } client)
        {
            return;
        }

        _started = true;
        try
        {
            var element = CreateWebView();

            // The host has no automation peer of its own; UI tools find the web view by this control's id.
            AutomationProperties.SetAutomationId(element, AutomationProperties.GetAutomationId(this));
            Content = element;
            var view = (IWebView2)element;
            await view.EnsureCoreWebView2Async(await WebViewEnvironment.GetAsync());

            var core = view.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsStatusBarEnabled = false;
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

            client.Attach(new WebBridge(core));
            core.Navigate(source.AbsoluteUri);
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            client.OnLoadFailed(ex.Message);
        }
    }
}
