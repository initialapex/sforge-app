using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// <c>views:ArrivalGuard.IsOn="True"</c> on the root of a card whose data context is <see cref="IArriving"/>: while its
/// clock holds, a click, Enter or Space on a button of the card does nothing but call <see cref="IArriving.OnEarlyPress"/>
/// (arrival-guard). Scrolling, selecting and typing go on as usual. <see cref="DecisionKeys"/> asks it for the other keys.
/// </summary>
public static class ArrivalGuard
{
    public static readonly DependencyProperty IsOnProperty = DependencyProperty.RegisterAttached(
        "IsOn", typeof(bool), typeof(ArrivalGuard), new PropertyMetadata(false, OnIsOnChanged));

    public static bool GetIsOn(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(IsOnProperty);
    }

    public static void SetIsOn(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IsOnProperty, value);
    }

    /// <summary>True on a button of the card that works at once: 復原, which sends nothing and has a few seconds only.</summary>
    public static readonly DependencyProperty IsExemptProperty = DependencyProperty.RegisterAttached(
        "IsExempt", typeof(bool), typeof(ArrivalGuard), new PropertyMetadata(false));

    public static bool GetIsExempt(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(IsExemptProperty);
    }

    public static void SetIsExempt(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IsExemptProperty, value);
    }

    // The guarded card around an element; what is below the card inherits it.
    private static readonly DependencyProperty CardProperty = DependencyProperty.RegisterAttached(
        "Card", typeof(FrameworkElement), typeof(ArrivalGuard), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    static ArrivalGuard()
    {
        // On the buttons themselves: a press of the left button does not route through the card.
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnButtonMouseDown));
        EventManager.RegisterClassHandler(typeof(ButtonBase), Keyboard.PreviewKeyDownEvent, new KeyEventHandler(OnButtonKeyDown));
    }

    private static void OnIsOnChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not FrameworkElement card)
        {
            return;
        }

        card.PreviewKeyDown -= OnCardKeyDown;
        card.ClearValue(CardProperty);
        if (e.NewValue is true)
        {
            card.SetValue(CardProperty, card);
            card.PreviewKeyDown += OnCardKeyDown;
        }
    }

    private static void OnButtonMouseDown(object sender, MouseButtonEventArgs e) => StopEarly(sender, e);

    private static void OnButtonKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space))
        {
            return;
        }

        StopEarly(sender, e);
        if (e.IsRepeat && ((DependencyObject)sender).GetValue(CardProperty) is not null)
        {
            // A key held since the last card must not press what took its place, however long it is held.
            e.Handled = true;
        }
    }

    private static void OnCardKeyDown(object sender, KeyEventArgs e)
    {
        var card = (FrameworkElement)sender;
        if (e.Key == Key.Enter && e.OriginalSource is not (ButtonBase or TextBoxBase { IsReadOnly: false }) && HasDefaultButton(card))
        {
            StopEarly(card, e);
        }
    }

    /// <summary>Stops a press on <paramref name="pressed"/>, or on what is in it, while the card around it holds.</summary>
    /// <returns>True when the press does not count.</returns>
    internal static bool StopEarly(object pressed, RoutedEventArgs e)
    {
        if (pressed is not DependencyObject element || GetIsExempt(element)
            || element.GetValue(CardProperty) is not FrameworkElement { DataContext: IArriving { Arrival.IsHolding: true } item })
        {
            return false;
        }

        e.Handled = true;
        item.OnEarlyPress();
        return true;
    }

    // Enter outside the buttons presses the default one.
    private static bool HasDefaultButton(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Button { IsDefault: true, IsVisible: true } || HasDefaultButton(child))
            {
                return true;
            }
        }

        return false;
    }
}
