using System.Windows.Controls;
using System.Windows.Input;

namespace Sforge.App.Views;

/// <summary>
/// A row that scrolls sideways under the mouse wheel when it is wider than its place. Its style (AppStyles.xaml) gives it
/// a thin scroll bar that shows only then.
/// </summary>
public sealed class SidewaysScrollViewer : ScrollViewer
{
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (ScrollableWidth > 0)
        {
            ScrollToHorizontalOffset(HorizontalOffset - e.Delta);
            e.Handled = true;
        }

        base.OnPreviewMouseWheel(e);
    }
}
