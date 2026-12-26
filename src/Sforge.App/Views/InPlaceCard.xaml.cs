using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>What an expanded row shows below itself. View concerns only: the focus, and that the page scrolls, not the card.</summary>
public partial class InPlaceCard : UserControl
{
    // The titles of what is not in the card: how the matter ended, the failed agent and the one that stopped.
    private static readonly string[] OtherTitles = ["handled", "failure", "paused"];

    public InPlaceCard()
    {
        InitializeComponent();
        Waiting.FocusLeft += _ => FocusOtherTitle();
    }

    /// <summary>The card that an element is in; null outside of any.</summary>
    internal static InPlaceCard? Around(object? element)
    {
        for (var at = element as DependencyObject; at is not null; at = ParentOf(at))
        {
            if (at is InPlaceCard card)
            {
                return card;
            }
        }

        return null;
    }

    /// <summary>The card that shows below an element; null without one.</summary>
    internal static InPlaceCard? Below(DependencyObject element)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
        {
            var child = VisualTreeHelper.GetChild(element, i);
            if ((child as InPlaceCard ?? Below(child)) is { IsVisible: true } card)
            {
                return card;
            }
        }

        return null;
    }

    /// <summary>Shift+Tab in the card.</summary>
    /// <returns>False when no control of the card is before the one that had the focus.</returns>
    internal bool MoveBack() =>
        (Keyboard.FocusedElement as UIElement)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous)) == true
        && ReferenceEquals(Around(Keyboard.FocusedElement), this);

    /// <summary>The element around another one, also around a run of text.</summary>
    internal static DependencyObject? ParentOf(DependencyObject element) =>
        element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);

    // The row stays where it is, and the page scrolls just as far as the card needs, at most until the row is on top.
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        for (var at = ParentOf(this); at is not null; at = ParentOf(at))
        {
            if (at is ContentPresenter { Content: RowHolder } row)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => row.BringIntoView());
                return;
            }
        }
    }

    private bool FocusOtherTitle() => OtherTitles.Any(t => TitleFocus.Move(this, t));

    // The next matter came with the press: Enter on its title answers nothing. The button has gone, but WPF takes the focus
    // from it only later.
    private void OnNext(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        if (IsLoaded && !NextButton.IsVisible && (NextButton.IsKeyboardFocused || TitleFocus.HasFallenFrom(this)) && !Waiting.TakeFocus())
        {
            FocusOtherTitle();
        }
    });

    // What cannot scroll in the card leaves the wheel to the page.
    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        for (var at = e.OriginalSource as DependencyObject; at is not null && !ReferenceEquals(at, this); at = ParentOf(at))
        {
            if (at is ScrollViewer { ScrollableHeight: > 0 } inner && (e.Delta > 0 ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight))
            {
                return;
            }
        }

        if (ParentOf(this) is UIElement around)
        {
            e.Handled = true;
            around.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
        }
    }
}
