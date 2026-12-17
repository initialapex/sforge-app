using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Sforge.App.Views;

public partial class WorkspaceDetailView : UserControl
{
    public WorkspaceDetailView()
    {
        InitializeComponent();
    }

    // A section chip of the review bar scrolls its section to the top of the spec (view-only behavior).
    private void OnSectionChip(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string key } && FindName("SpecSection_" + key) is FrameworkElement { IsVisible: true } section)
        {
            var top = section.TransformToAncestor(Scroller).Transform(new Point(0, 0)).Y;
            Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset + top);
        }
    }

    // The submit panel's overall comment takes the focus when the panel opens.
    private void OnFocusWhenShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement { IsLoaded: true } element)
        {
            // After layout: a control that has just become visible cannot take the focus yet.
            element.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => element.Focus());
        }
    }
}
