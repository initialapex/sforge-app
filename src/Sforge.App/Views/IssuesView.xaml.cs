using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>The Issues page. View concerns only: Ctrl+F, and the focus when the page or the new-issue form shows.</summary>
public partial class IssuesView : UserControl
{
    public IssuesView()
    {
        InitializeComponent();
    }

    // The page shows with the focus in the search box (issues-mockup).
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => SearchBox.Focus());
    }

    // Ctrl+F moves to the search box.
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }

    // The form takes the focus in its title when it opens.
    private void OnNewIssueTitleShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            // After layout: a control that has just become visible cannot take the focus yet.
            NewIssueTitleBox.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => NewIssueTitleBox.Focus());
        }
    }
}
