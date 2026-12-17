using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Wpf;
using Sforge.App.Tests.Brand;
using Sforge.App.Views.Web;

namespace Sforge.App.Tests.Views;

/// <summary>
/// A key the web page does not consume itself reaches WPF the way the WebView2 control forwards it: as its own
/// KeyEventArgs, raised as PreviewKeyDown on the control, which the control turns into a bubbling KeyDown. The
/// browser drops the key when WPF marks it handled. Editing keys of a text field must stay in the page: no WPF
/// ancestor (a TabControl takes Home and End) may see them, and they stay unhandled for the browser.
/// </summary>
public sealed class AppWebViewKeyTests
{
    public static TheoryData<Key> EditingKeys => new(
        Key.Home, Key.End, Key.PageUp, Key.PageDown, Key.Left, Key.Right, Key.Up, Key.Down);

    [Theory]
    [Trait("AC", "textkeys.web-page-keys-stay")]
    [MemberData(nameof(EditingKeys))]
    public void AnEditingKeyFromThePage_StaysInThePage(Key key) => AppResources.Run(() =>
    {
        using var host = new Host();

        var args = host.Forward(key);

        Assert.Equal(1, host.Tabs.SelectedIndex);
        Assert.False(args.Handled, $"{key} was marked handled, so the browser would drop it.");
        Assert.DoesNotContain(key, host.KeysSeenByWindow);
    });

    [Fact]
    [Trait("AC", "textkeys.web-page-keys-stay")]
    public void AnotherKeyFromThePage_StillReachesTheWindow() => AppResources.Run(() =>
    {
        using var host = new Host();

        host.Forward(Key.Escape);

        Assert.Contains(Key.Escape, host.KeysSeenByWindow);
    });

    /// <summary>A shown window with a TabControl of three tabs; the app's web view is on the selected middle one.</summary>
    private sealed class Host : IDisposable
    {
        // The control's own key event args (internal): only those are turned into a bubbling KeyDown.
        private static readonly Type ForwardedArgs = typeof(WebView2).Assembly
            .GetType("Microsoft.Web.WebView2.Wpf.WebView2Base+WebView2KeyEventArgs", throwOnError: true)!;

        private readonly Window _window;

        public Host()
        {
            View = new AppWebView();
            Tabs = new TabControl();
            Tabs.Items.Add(new TabItem { Header = "first", Content = new TextBlock() });
            Tabs.Items.Add(new TabItem { Header = "web", Content = View });
            Tabs.Items.Add(new TabItem { Header = "last", Content = new TextBlock() });
            Tabs.SelectedIndex = 1;

            _window = new Window
            {
                Content = Tabs,
                Width = 400,
                Height = 300,
                Left = -10000,
                Top = -10000,
                ShowInTaskbar = false,
                ShowActivated = false,
            };
            _window.KeyDown += (_, e) => KeysSeenByWindow.Add(e.Key);
            _window.Show();
            _window.UpdateLayout();
        }

        public AppWebView View { get; }

        public TabControl Tabs { get; }

        public List<Key> KeysSeenByWindow { get; } = [];

        /// <summary>Raises the key on the web view as the WebView2 control does for a key the page did not consume.</summary>
        public KeyEventArgs Forward(Key key)
        {
            var source = PresentationSource.FromVisual(View) ?? throw new InvalidOperationException("The web view is not shown.");
            var args = (KeyEventArgs)Activator.CreateInstance(
                ForwardedArgs,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                binder: null,
                [Keyboard.PrimaryDevice, source, Environment.TickCount, key],
                culture: null)!;
            args.RoutedEvent = UIElement.PreviewKeyDownEvent;
            View.RaiseEvent(args);
            return args;
        }

        public void Dispose()
        {
            _window.Close();
            View.Dispose();
        }
    }
}
