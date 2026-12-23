using System.Windows;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>The decision cards of the 規格 tab; merged into the view's resources.</summary>
public partial class DecisionCards : ResourceDictionary
{
    public DecisionCards()
    {
        InitializeComponent();
    }

    // A control that appears on a click (the 其他 answer) takes the focus, so the developer
    // types at once. One already shown when the page loads leaves the focus where it is.
    private void OnFocusWhenShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement { IsLoaded: true } element)
        {
            // After layout: a control that has just become visible cannot take the focus yet.
            element.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => element.Focus());
        }
    }
}
