using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>The inbox. View concerns only: it brings the item that 總覽 asked for into view and focuses it.</summary>
public partial class InboxView : UserControl
{
    public InboxView()
    {
        InitializeComponent();

        // The ViewModel lives as long as the app, this view only until the next page. The item may have been asked for
        // before the view was made.
        Loaded += (_, _) =>
        {
            if (DataContext is InboxViewModel inbox)
            {
                inbox.PropertyChanged -= OnInboxChanged;
                inbox.PropertyChanged += OnInboxChanged;
                ShowItem();
            }
        };
        Unloaded += (_, _) =>
        {
            if (DataContext is InboxViewModel inbox)
            {
                inbox.PropertyChanged -= OnInboxChanged;
            }
        };
    }

    private void OnInboxChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InboxViewModel.ItemToShow))
        {
            ShowItem();
        }
    }

    private void ShowItem()
    {
        if ((DataContext as InboxViewModel)?.TakeItemToShow() is not { } item)
        {
            return;
        }

        // After layout: the item may have arrived with this very change.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (Find(this, item) is { } container)
            {
                container.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                container.BringIntoView();
            }
        });
    }

    private static ContentPresenter? Find(DependencyObject parent, InboxItemViewModel item)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child is ContentPresenter presenter && ReferenceEquals(presenter.Content, item) ? presenter : Find(child, item)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
