using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// The keyboard focus of the question of 收尾 in a row, set on its 取消: each new step of the question, such as a list with
/// other files than the one just confirmed, starts there while the focus is in the row.
/// </summary>
public static class CloseQuestion
{
    public static readonly DependencyProperty StripProperty = DependencyProperty.RegisterAttached(
        "Strip", typeof(CloseStrip), typeof(CloseQuestion), new PropertyMetadata(null, OnStripChanged));

    public static CloseStrip? GetStrip(DependencyObject element) => (CloseStrip?)element.GetValue(StripProperty);

    public static void SetStrip(DependencyObject element, CloseStrip? value) => element.SetValue(StripProperty, value);

    private static void OnStripChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is CloseStrip { IsClosing: false } && d is Button cancel)
        {
            // After the list gave the focus back to the row (KeptItemsControl.RestoreFocus).
            cancel.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (ItemsControl.ContainerFromElement(null, cancel) is UIElement { IsKeyboardFocusWithin: true })
                {
                    cancel.Focus();
                }
            });
        }
    }
}
