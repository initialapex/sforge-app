using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// What a list whose rows expand in their place does with the keyboard: Esc collapses the row, and the focus goes where the
/// rows ask for it (esc-keeps-draft, after-send decisions). A list that goes out of sight leaves no row expanded.
/// </summary>
/// <typeparam name="TPage">The view model of the page. It outlives its views: navigation makes a new one for every showing.</typeparam>
internal sealed class InPlaceUse<TPage>
    where TPage : class
{
    private readonly FrameworkElement _list;
    private readonly Func<TPage, InPlaceRows?> _of;
    private readonly Func<string, bool> _focus;
    private InPlaceRows? _rows;

    // The element of the list that had the focus last, and its row: one that has just gone is in no row any more.
    private (IInputElement Element, string? Row)? _last;

    private InPlaceUse(FrameworkElement list, Func<TPage, InPlaceRows?> of, Func<string, bool> focus)
    {
        _list = list;
        _of = of;
        _focus = focus;
        list.DataContextChanged += (_, _) => Attach();
        list.IsVisibleChanged += (_, _) => Attach();
        list.KeyDown += OnKeyDown;
        list.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnPressed), handledEventsToo: true);
        list.AddHandler(Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler(OnPressed), handledEventsToo: true);
        list.GotKeyboardFocus += (_, e) => _last = (e.NewFocus, RowOf(e.NewFocus));
    }

    /// <param name="focus">Focuses the button with an AutomationId; false when it does not show.</param>
    public static InPlaceUse<TPage> Follow(FrameworkElement list, Func<TPage, InPlaceRows?> of, Func<string, bool> focus) => new(list, of, focus);

    /// <summary>
    /// After 返回 of the detail page the list stands as the developer left it, with the focus on the same row or the one in its
    /// place (back-to-origin decision).
    /// </summary>
    /// <returns>False when the page opens as always.</returns>
    public bool Restore()
    {
        if (_rows?.TakeReturn() is not var (button, offset) || !Focus(button))
        {
            return false;
        }

        if (Scroller is { } scroller && Keyboard.FocusedElement is FrameworkElement row)
        {
            // The focus scrolls to all of the row, of which only a part may have been in view.
            scroller.ScrollToVerticalOffset(offset);
            scroller.UpdateLayout();
            var top = row.TranslatePoint(default, scroller).Y;
            if (top + row.ActualHeight <= 0 || top >= scroller.ViewportHeight)
            {
                row.BringIntoView();
            }
        }

        return true;
    }

    private ScrollViewer? Scroller
    {
        get
        {
            DependencyObject? at = _list;
            while (at is not null and not ScrollViewer)
            {
                at = VisualTreeHelper.GetParent(at);
            }

            return at as ScrollViewer;
        }
    }

    // Before what the press does: it may open the page of the row.
    private void OnPressed(object sender, RoutedEventArgs e)
    {
        if (RowOf(e.OriginalSource as IInputElement) is { } row)
        {
            _rows?.Press(row, Scroller?.VerticalOffset ?? 0);
        }
    }

    // A view that is replaced has lost its DataContext when it goes: the rows of before still hear of it.
    private void Attach()
    {
        var rows = _list.IsVisible && _list.DataContext is TPage page ? _of(page) : null;
        if (ReferenceEquals(rows, _rows))
        {
            return;
        }

        var before = _rows;
        _rows = rows;
        if (before is not null)
        {
            before.FocusRequested -= OnFocusRequested;
            before.NextRequested -= OnNextRequested;
            before.Leave();
        }

        if (rows is not null)
        {
            rows.FocusRequested += OnFocusRequested;
            rows.NextRequested += OnNextRequested;
            rows.Refresh();
        }
    }

    // What is in the card takes Esc first: each press goes one step back.
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && e.KeyboardDevice.Modifiers == ModifierKeys.None && RowOf(Keyboard.FocusedElement) is { } row && _rows?.StepBack(row) == true)
        {
            e.Handled = true;
        }
    }

    private void OnNextRequested(object? sender, EventArgs e)
    {
        var focused = Keyboard.FocusedElement;
        var at = RowOf(focused) ?? (focused is DependencyObject element ? AutomationProperties.GetAutomationId(element) : null);
        if (_rows?.NextAfter(at) is { } next)
        {
            Focus(next);
        }
    }

    // After the change of the hub that asks for it: moving the focus may end the hold of a countdown, which is a change too.
    private void OnFocusRequested(object? sender, RowFocusRequest e)
    {
        var isThere = e.From is null || (_last is var (element, row) && row == e.From && ReferenceEquals(element, Keyboard.FocusedElement));
        _list.Dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
        {
            if (_list.IsVisible && (isThere || TitleFocus.HasFallenFrom(_list)))
            {
                Focus(e.ButtonId);
            }
        });
    }

    private bool Focus(string buttonId)
    {
        _list.UpdateLayout();
        if (!_focus(buttonId))
        {
            return false;
        }

        KeptItemsControl.DropRestores();
        return true;
    }

    private static string? RowOf(IInputElement? element)
    {
        for (var at = element as DependencyObject; at is not null; at = InPlaceCard.ParentOf(at))
        {
            if (at is FrameworkElement { DataContext: IListRow row })
            {
                return row is WorkspaceRowViewModel or PendingRowViewModel ? row.AutomationId : null;
            }
        }

        return null;
    }
}
