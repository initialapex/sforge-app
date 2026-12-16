using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// The 對話 page. View concerns only: the keys of the list (Delete asks, Esc cancels), Ctrl+F, and the focus that
/// follows them (刪除 of a row's question, the new-chat prompt in the web page). The main window keeps one instance
/// and hides it on other pages, so the web page in the middle is never reloaded.
/// </summary>
public partial class ChatsView : UserControl
{
    private ChatsViewModel? _chats;

    public ChatsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) =>
        {
            Follow(DataContext as ChatsViewModel);
            FocusPromptOfDraft();
        };
        Unloaded += (_, _) => Follow(null);
        IsVisibleChanged += (_, _) => FocusPromptOfDraft();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) => Follow(e.NewValue as ChatsViewModel);

    private void Follow(ChatsViewModel? chats)
    {
        if (_chats is not null)
        {
            _chats.PropertyChanged -= OnChatsChanged;
        }

        // DataContextChanged and Loaded may both follow the same page: the old subscription is gone first.
        _chats = chats;
        if (_chats is not null)
        {
            _chats.PropertyChanged += OnChatsChanged;
        }
    }

    private void OnChatsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChatsViewModel.Selected))
        {
            FocusPromptOfDraft();
        }
    }

    // The draft's prompt is in the web page: the keyboard goes there (the page focuses its box itself).
    private void FocusPromptOfDraft()
    {
        if (IsLoaded && IsVisible && _chats?.Selected is { IsDraft: true })
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, PageView.FocusPage);
        }
    }

    private void OnFind(object sender, ExecutedRoutedEventArgs e)
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnListPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_chats is null)
        {
            return;
        }

        var asking = _chats.Rows.FirstOrDefault(r => r.IsConfirmingDelete);
        if (e.Key == Key.Escape && asking is not null)
        {
            _chats.CancelDeleteCommand.Execute(asking);
            FocusRow(asking);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && asking is null && ChatList.SelectedItem is ChatRowViewModel { CanDelete: true } row)
        {
            _chats.DeleteCommand.Execute(row);
            e.Handled = true;
        }
    }

    // 刪除 takes the focus as soon as the question shows: Delete then Enter deletes.
    private void OnConfirmVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Button { IsVisible: true } button)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => button.Focus());
        }
    }

    private void FocusRow(ChatRowViewModel row) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => (ChatList.ItemContainerGenerator.ContainerFromItem(row) as ListBoxItem)?.Focus());
}
