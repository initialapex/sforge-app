using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

public partial class WorkspacesView : UserControl
{
    // The scroll position of 已結束. Navigation builds a new view for every showing of the page, so the position is
    // kept here, outside the instance: ‹ 工作區 from a finished workshop returns to it (finished-design).
    private static double _finishedOffset;

    // False until this view restored the position: the first layout of a new view scrolls to the top and must not
    // overwrite it.
    private bool _restored;

    public WorkspacesView()
    {
        InitializeComponent();
    }

    // Ctrl+F moves to the search box of 已結束 (finished-search); 進行中 has none.
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && DataContext is WorkspacesViewModel { ShowFinished: true })
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }

    // The new-task box takes the focus whenever it shows: the page opened under 進行中, or 進行中 was picked (mockup-v1).
    private void OnNewTaskBoxShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            // After layout: a control that has just become visible cannot take the focus yet.
            NewTaskBox.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => NewTaskBox.Focus());
        }
    }

    private void OnScrollerLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is WorkspacesViewModel { ShowFinished: true })
        {
            Scroller.ScrollToVerticalOffset(_finishedOffset);
        }

        _restored = true;
    }

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        // The search box's own scroll viewer raises this event too.
        if (_restored && ReferenceEquals(e.OriginalSource, Scroller) && DataContext is WorkspacesViewModel { ShowFinished: true })
        {
            _finishedOffset = e.VerticalOffset;
        }
    }
}
