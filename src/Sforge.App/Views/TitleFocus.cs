using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>
/// Where the keyboard focus lands after the click on a Windows notice: on a title, never on a button (never-steal-focus
/// decision). <see cref="OfProperty"/> marks a title with the matter of its card or chat, or with <see cref="Page"/>.
/// </summary>
public static class TitleFocus
{
    /// <summary>Marks the title of a page, or of what stands beside a list.</summary>
    public const string Page = "page";

    /// <summary>Marks the title of a list, for when nothing stands beside it.</summary>
    public const string List = "list";

    public static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached(
        "Of", typeof(string), typeof(TitleFocus), new PropertyMetadata(null));

    public static string? GetOf(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (string?)element.GetValue(OfProperty);
    }

    public static void SetOf(DependencyObject element, string? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(OfProperty, value);
    }

    /// <summary>Focuses the title of the matter, else that of the page, once the page that was just opened is laid out.</summary>
    public static void Request(Window window, string? matter)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Move(window, matter));
    }

    /// <summary>Moves the focus now; false when no title shows.</summary>
    public static bool Move(DependencyObject root, string? matter)
    {
        var titles = Titles(root).ToList();
        if ((titles.Find(t => matter is not null && GetOf(t) == matter) ?? titles.Find(t => GetOf(t) == Page) ?? titles.Find(t => GetOf(t) == List)) is not { } title)
        {
            return false;
        }

        // A title takes the focus only this once: Tab never stops at it.
        if (!title.Focusable)
        {
            KeyboardNavigation.SetIsTabStop(title, false);
            title.Focusable = true;
            title.LostKeyboardFocus += OnLostFocus;
            title.KeyDown += OnKeyDown;
        }

        title.BringIntoView();
        return title.Focus();
    }

    /// <summary>
    /// True when the focus is on nothing that the developer chose, after its element below <paramref name="part"/> has gone: on
    /// what is around the part, or on nothing in a window that has just come back.
    /// </summary>
    internal static bool HasFallenFrom(Visual part) => Keyboard.FocusedElement switch
    {
        null => Window.GetWindow(part) is { IsActive: true },
        Visual focused => focused.IsAncestorOf(part),
        _ => false,
    };

    private static void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Null: another window has the focus, and Windows gives it back to the title.
        if (e.NewFocus is null)
        {
            return;
        }

        var title = (FrameworkElement)sender;
        title.LostKeyboardFocus -= OnLostFocus;
        title.KeyDown -= OnKeyDown;
        title.Focusable = false;
    }

    // While the focus is in a card, Enter would press its default button.
    private static void OnKeyDown(object sender, KeyEventArgs e) => e.Handled |= e.Key is Key.Enter or Key.Space;

    private static IEnumerable<FrameworkElement> Titles(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { IsVisible: false })
            {
                continue;
            }

            if (child is FrameworkElement title && GetOf(title) is not null)
            {
                yield return title;
            }

            foreach (var below in Titles(child))
            {
                yield return below;
            }
        }
    }
}
