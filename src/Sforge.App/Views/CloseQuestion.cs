using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// What each new step of the question of 收尾 does to the page, set on the border around its <see cref="TextAndActionsPanel"/>:
/// the question scrolls into view, and in a row the keyboard focus starts at 取消 while it is in that row. The detail page
/// moves its focus itself.
/// </summary>
public static class CloseQuestion
{
    public static readonly DependencyProperty StripProperty = DependencyProperty.RegisterAttached(
        "Strip", typeof(CloseStrip), typeof(CloseQuestion), new PropertyMetadata(null, OnStripChanged));

    public static CloseStrip? GetStrip(DependencyObject element) => (CloseStrip?)element.GetValue(StripProperty);

    public static void SetStrip(DependencyObject element, CloseStrip? value) => element.SetValue(StripProperty, value);

    private static void OnStripChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not CloseStrip { IsClosing: false } || d is not Border question)
        {
            return;
        }

        // A page or a row that is drawn anew shows a question that was already open: no reason to scroll to it.
        var isNewStep = question.IsLoaded;

        // After the layout, and after the list gave the focus back to the row (KeptItemsControl.RestoreFocus).
        question.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!question.IsVisible || question.Child is not TextAndActionsPanel { Children: [_, Panel { Children: [Button cancel, ..] } actions] })
            {
                return;
            }

            if (ItemsControl.ContainerFromElement(null, question) is UIElement { IsKeyboardFocusWithin: true })
            {
                cancel.Focus();
            }

            // Not left to the focus: a button that already has it does not scroll when the question grows above it.
            if (isNewStep)
            {
                question.BringIntoView();
                question.UpdateLayout();

                // In a window lower than the question, its buttons.
                actions.BringIntoView();
            }
        });
    }
}
