using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>
/// Says when the developer uses a list, so that its rows keep their places (no-reorder-in-use, reorder-hold decisions):
/// while the pointer is over it, and while the focus is in it once a key or a mouse button was pressed there. A focus that
/// the page sets by itself is no use of it.
/// </summary>
internal sealed class ListUse
{
    private readonly UIElement _list;
    private readonly Action<bool> _changed;
    private bool _isPointerOver;
    private bool _isFocusUsed;
    private bool _isInUse;

    private ListUse(UIElement list, Action<bool> changed)
    {
        _list = list;
        _changed = changed;
        list.MouseEnter += (_, _) => Set(isPointerOver: true, _isFocusUsed);
        list.MouseLeave += (_, _) => Set(isPointerOver: false, _isFocusUsed);

        // The list handles the arrow keys itself.
        list.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler((_, _) => OnPressed()), handledEventsToo: true);
        list.AddHandler(Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => OnPressed()), handledEventsToo: true);
        list.IsKeyboardFocusWithinChanged += OnFocusWithinChanged;
        list.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false)
            {
                Set(isPointerOver: false, isFocusUsed: false);
            }
        };
    }

    /// <summary>Calls <paramref name="changed"/> whenever the use of <paramref name="list"/> begins or ends.</summary>
    public static void Follow(UIElement list, Action<bool> changed) => _ = new ListUse(list, changed);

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
            _changed(_isInUse);
        }
    }
}
