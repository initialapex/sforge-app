using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>
/// A row that scrolls sideways under the mouse wheel when it is wider than its place. Its style (AppStyles.xaml) gives it
/// a thin scroll bar that shows only then. The element in it marked <see cref="IsCurrentProperty"/> comes into view when it
/// gets the mark and when the row or its place changes its width.
/// </summary>
public sealed class SidewaysScrollViewer : ScrollViewer
{
    /// <summary>True for the selected element of the row (a tab, a chip).</summary>
    public static readonly DependencyProperty IsCurrentProperty =
        DependencyProperty.RegisterAttached("IsCurrent", typeof(bool), typeof(SidewaysScrollViewer), new PropertyMetadata(false, OnIsCurrentChanged));

    public static bool GetIsCurrent(DependencyObject element) => (bool)element.GetValue(IsCurrentProperty);

    public static void SetIsCurrent(DependencyObject element, bool value) => element.SetValue(IsCurrentProperty, value);

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (ScrollableWidth > 0)
        {
            ScrollToHorizontalOffset(HorizontalOffset - e.Delta);
            e.Handled = true;
        }

        base.OnPreviewMouseWheel(e);
    }

    protected override void OnScrollChanged(ScrollChangedEventArgs e)
    {
        base.OnScrollChanged(e);
        if (e.ExtentWidthChange != 0 || e.ViewportWidthChange != 0)
        {
            ShowCurrent();
        }
    }

    // After layout: the mark often comes while the row is still being built, and a selected tab or chip gets wider.
    private static void OnIsCurrentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            d.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                var parent = d;
                while (parent is not null and not SidewaysScrollViewer)
                {
                    parent = VisualTreeHelper.GetParent(parent);
                }

                (parent as SidewaysScrollViewer)?.ShowCurrent();
            });
        }
    }

    // Only this row scrolls: BringIntoView would also move what it lies in.
    private void ShowCurrent()
    {
        if (ScrollableWidth <= 0 || Content is not Visual row || Current(row) is not FrameworkElement current)
        {
            return;
        }

        var left = current.TransformToAncestor(row).Transform(new Point(0, 0)).X;
        var right = left + current.ActualWidth;
        if (left < HorizontalOffset || current.ActualWidth > ViewportWidth)
        {
            ScrollToHorizontalOffset(left);
        }
        else if (right > HorizontalOffset + ViewportWidth)
        {
            ScrollToHorizontalOffset(right - ViewportWidth);
        }
    }

    private static DependencyObject? Current(DependencyObject root)
    {
        if (GetIsCurrent(root))
        {
            return root;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            if (Current(VisualTreeHelper.GetChild(root, i)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
