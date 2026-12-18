using System.Windows;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>The line comments of the 規格 tab (feature F); merged into the detail view's resources.</summary>
public partial class SpecReview : ResourceDictionary
{
    public SpecReview()
    {
        InitializeComponent();
    }

    // A box that appears on a click (+, 回覆, 編輯) takes the focus, so the developer types at once.
    private void OnFocusWhenShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement { IsLoaded: true } element)
        {
            // After layout: a control that has just become visible cannot take the focus yet.
            element.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => element.Focus());
        }
    }
}
