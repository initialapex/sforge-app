using System.Windows;
using System.Windows.Input;

namespace Sforge.App.Views;

/// <summary>
/// <c>views:WaitingCards.IsHere="True"</c> on what holds the cards that take an answer or a judgement: the page keeps its
/// place while the pointer or the keyboard focus is there (guards). A holder with a background has the room between its
/// cards too, so the way from one card to the next does not let the page go.
/// </summary>
public static class WaitingCards
{
    public static readonly DependencyProperty IsHereProperty = DependencyProperty.RegisterAttached(
        "IsHere", typeof(bool), typeof(WaitingCards), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>True while the pointer or the keyboard focus is on such a card; one that has left the page counts no more.</summary>
    internal static bool AreInUse => IsHere(Mouse.DirectlyOver) || IsHere(Keyboard.FocusedElement);

    public static bool GetIsHere(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(IsHereProperty);
    }

    public static void SetIsHere(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IsHereProperty, value);
    }

    private static bool IsHere(IInputElement? element) => element is DependencyObject at && GetIsHere(at);
}
