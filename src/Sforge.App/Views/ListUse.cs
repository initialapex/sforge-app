using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>
/// Says when the developer uses a list, so that its rows keep their places (no-reorder-in-use, reorder-hold decisions):
/// while the pointer is over it, and while the focus is in it once a key or a mouse button was pressed there. A focus that
/// the page sets by itself is no use of it.
/// </summary>
/// <typeparam name="TPage">The view model of the page. It outlives its views: navigation makes a new one for every showing.</typeparam>
internal sealed class ListUse<TPage>
    where TPage : class
{
    // The view that uses the list of a page now. An old view that goes late must not end the use of the new one.
    private static readonly ConditionalWeakTable<TPage, ListUse<TPage>> Users = [];

    private readonly FrameworkElement _list;
    private readonly Action<TPage, bool> _changed;
    private TPage? _page;
    private bool _isPointerOver;
    private bool _isFocusUsed;
    private bool _isInUse;

    private ListUse(FrameworkElement list, Action<TPage, bool> changed)
    {
        _list = list;
        _changed = changed;
        list.MouseEnter += (_, _) => Set(isPointerOver: true, _isFocusUsed);
        list.MouseLeave += (_, _) => Set(isPointerOver: false, _isFocusUsed);

        // The list handles the arrow keys itself.
        list.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler((_, _) => OnPressed()), handledEventsToo: true);
        list.AddHandler(Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => OnPressed()), handledEventsToo: true);

        // UI Automation presses without either.
        list.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) =>
        {
            if (list.IsKeyboardFocusWithin)
            {
                OnPressed();
            }
        }), handledEventsToo: true);
        list.IsKeyboardFocusWithinChanged += OnFocusWithinChanged;
        list.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false)
            {
                Set(isPointerOver: false, isFocusUsed: false);
            }
        };
    }

    /// <summary>Tells the page, the DataContext of <paramref name="list"/>, whenever the use of the list begins or ends.</summary>
    public static void Follow(FrameworkElement list, Action<TPage, bool> changed) => _ = new ListUse<TPage>(list, changed);

    private void OnPressed() => Set(_isPointerOver, isFocusUsed: true);

    private void OnFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            // Tab brought the developer here.
            if (Keyboard.IsKeyDown(Key.Tab))
            {
                OnPressed();
            }

            return;
        }

        // A row that changes under the focus loses it for a moment: the list gives it back at Loaded, before this looks.
        _list.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!_list.IsKeyboardFocusWithin)
            {
                Set(_isPointerOver, isFocusUsed: false);
            }
        });
    }

    private void Set(bool isPointerOver, bool isFocusUsed)
    {
        (_isPointerOver, _isFocusUsed) = (isPointerOver, isFocusUsed);
        if (_isInUse != (isPointerOver || isFocusUsed))
        {
            _isInUse = !_isInUse;
            Tell();
        }
    }

    // A view that is replaced has lost its DataContext when it goes: the page that heard of the begin also hears of the end.
    private void Tell()
    {
        if (_isInUse)
        {
            _page = _list.DataContext as TPage;
            if (_page is not null)
            {
                Users.AddOrUpdate(_page, this);
                _changed(_page, true);
            }
        }
        else if (_page is { } page)
        {
            _page = null;
            if (Users.TryGetValue(page, out var user) && user == this)
            {
                Users.Remove(page);
                _changed(page, false);
            }
        }
    }
}
