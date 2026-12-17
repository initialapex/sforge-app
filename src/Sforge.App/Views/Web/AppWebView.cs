using System.Windows.Input;
using Microsoft.Web.WebView2.Wpf;

namespace Sforge.App.Views.Web;

/// <summary>The WebView2 control of the app's pages.</summary>
/// <remarks>
/// WebView2 raises each accelerator key the page did not consume as PreviewKeyDown on itself and, in
/// OnPreviewKeyDown, re-raises it as a bubbling KeyDown; the browser drops the key when WPF marks it handled. A
/// TabControl above the view takes Home and End (and the navigation rail the arrows and Page Up/Down), so a caret
/// key in a web text field would switch the app's page. Those keys are not re-raised: no WPF ancestor sees them,
/// they stay unhandled, and the browser moves the caret. Every other key bubbles as before.
/// </remarks>
public sealed class AppWebView : WebView2
{
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (!StaysInPage(e))
        {
            base.OnPreviewKeyDown(e);
        }
    }

    // The KeyUp side mirrors KeyDown, so ancestors never see a lone KeyUp of a key whose KeyDown they missed.
    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (!StaysInPage(e))
        {
            base.OnPreviewKeyUp(e);
        }
    }

    // Caret keys of a text field, with any modifiers (Alt chords arrive as Key.System).
    private static bool StaysInPage(KeyEventArgs e) =>
        (e.Key == Key.System ? e.SystemKey : e.Key) is Key.Home or Key.End or Key.PageUp or Key.PageDown
            or Key.Left or Key.Right or Key.Up or Key.Down;
}
