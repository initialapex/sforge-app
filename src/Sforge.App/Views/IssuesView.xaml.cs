using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>The Issues page. View concerns only: Ctrl+F, and the focus when the page or the new-issue form shows.</summary>
public partial class IssuesView : UserControl
{
    public IssuesView()
    {
        InitializeComponent();
    }

    // The ViewModel lives as long as the app, this view only until the next page.
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is IssuesViewModel issues)
        {
            issues.RowFocusRequested -= OnRowFocusRequested;
        }
    }

    // The issue chosen on 總覽: its row, in place of the search box that the page opens with.
    private void OnRowFocusRequested(object? sender, IssueRowViewModel row) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            IssueList.ScrollIntoView(row);
            (IssueList.ItemContainerGenerator.ContainerFromItem(row) as ListBoxItem)?.Focus();
        });

    // The page shows with the focus in the search box (issues-mockup).
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => SearchBox.Focus());
        if (DataContext is IssuesViewModel issues)
        {
            issues.RowFocusRequested -= OnRowFocusRequested;
            issues.RowFocusRequested += OnRowFocusRequested;
        }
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
