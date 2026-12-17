using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Sforge.App.Views;

public partial class InboxView : UserControl
{
    public InboxView()
    {
        InitializeComponent();
    }

    // A text box that appears on a click (拒絕原因, the 其他 answer) takes the focus, so the developer types at once.
    // One already open when the page loads (a 其他 answer kept in the draft) leaves the focus where it is.
    private void OnFocusWhenShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement { IsLoaded: true } box)
        {
            // After layout: a control that has just become visible cannot take the focus yet.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => box.Focus());
        }
    }
}
