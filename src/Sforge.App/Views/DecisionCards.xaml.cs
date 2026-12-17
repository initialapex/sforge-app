using System.Windows;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>The decision cards shared by the inbox and the 規格 tab; merged into each view's resources.</summary>
public partial class DecisionCards : ResourceDictionary
{
    public DecisionCards()
    {
        InitializeComponent();
    }

    // A control that appears on a click (the 其他 answer, 取消 of the confirmation) takes the focus, so the developer
    // types or answers at once. One already shown when the page loads leaves the focus where it is.
    private void OnFocusWhenShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement { IsLoaded: true } element)
        {
            // After layout: a control that has just become visible cannot take the focus yet.
            element.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => element.Focus());
        }
    }
}
