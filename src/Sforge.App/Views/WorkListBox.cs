using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// The list of the workspaces page: headers, and rows that open something beside it. The item template is bound to a
/// <see cref="RowHolder"/>.
/// </summary>
/// <remarks>
/// The page derives new rows on every change of the hub. A row with the same AutomationId keeps its control, so the focus and
/// the scroll position stay, which an ItemsSource of new records would lose. The selected row is the one whose content or
/// chat shows: the page says which. The arrow keys move only the focus (screen-design decision).
/// </remarks>
public class WorkListBox : ListBox
{
    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
        nameof(Rows), typeof(IEnumerable<IListRow>), typeof(WorkListBox), new PropertyMetadata(null, (d, _) => ((WorkListBox)d).Update()));

    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(
        nameof(OpenCommand), typeof(ICommand), typeof(WorkListBox), new PropertyMetadata(null));

    private readonly ObservableCollection<RowHolder> _holders = [];
    private bool _isUpdating;

    // After a real key ListBox selects the item that the keyboard focus moves to, and here a selection opens the row.
    static WorkListBox() => EventManager.RegisterClassHandler(
        typeof(WorkListBox), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, e) => e.Handled = true));

    public WorkListBox() => ItemsSource = _holders;

    public IEnumerable<IListRow>? Rows
    {
        get => (IEnumerable<IListRow>?)GetValue(RowsProperty);
        set => SetValue(RowsProperty, value);
    }

    /// <summary>Opens the row that was clicked, or that Enter was pressed on.</summary>
    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    protected override DependencyObject GetContainerForItemOverride() => new WorkListItem();

    protected override bool IsItemItsOwnContainerOverride(object item) => item is WorkListItem;

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);

        // A header has its own buttons.
        ((WorkListItem)element).Focusable = item is RowHolder { Row: IOpenableRow };
    }

    /// <summary>The focus goes to the row with this AutomationId; false when the list has none.</summary>
    public bool FocusRow(string automationId) =>
        _holders.FirstOrDefault(h => h.Row.AutomationId == automationId) is { } holder && ContainerOf(holder)?.Focus() == true;

    internal void Open(RowHolder holder)
    {
        if (holder.Row is IOpenableRow row && OpenCommand?.CanExecute(row) == true)
        {
            OpenCommand.Execute(row);
        }
    }

    // A screen reader selects a row: that opens it. The page says then which one is selected.
    protected override void OnSelectionChanged(SelectionChangedEventArgs e)
    {
        base.OnSelectionChanged(e);
        if (!_isUpdating)
        {
            if (e.AddedItems is [RowHolder picked, ..])
            {
                Open(picked);
            }

            Select();
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.None || e.OriginalSource is not DependencyObject at)
        {
            return;
        }

        var index = IndexOf(at);
        e.Handled = e.Key switch
        {
            _ when index < 0 => false,
            Key.Down => MoveFocus(index, 1),
            Key.Up => MoveFocus(index, -1),
            Key.Home => MoveFocus(-1, 1),
            Key.End => MoveFocus(_holders.Count, -1),
            Key.Right => MoveInRow(index, at, 1),
            Key.Left => MoveInRow(index, at, -1),
            _ => false,
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && e.OriginalSource is WorkListItem { DataContext: RowHolder holder })
        {
            e.Handled = true;
            Open(holder);
            return;
        }

        base.OnKeyDown(e);
    }

    // The next row, or the next header that can be pressed.
    private bool MoveFocus(int from, int step)
    {
        for (var i = from + step; i >= 0 && i < _holders.Count; i += step)
        {
            if (ContainerOf(_holders[i]) is { } item && (item.Focusable ? (UIElement)item : ButtonsOf(item).FirstOrDefault(b => b.IsTabStop)) is { } stop && stop.Focus())
            {
                item.BringIntoView();
                return true;
            }
        }

        return true;
    }

    private bool MoveInRow(int index, DependencyObject at, int step)
    {
        if (ContainerOf(_holders[index]) is not { Focusable: true } item)
        {
            return false;
        }

        List<UIElement> stops = [item, .. ButtonsOf(item)];
        var from = stops.FindIndex(s => s.IsKeyboardFocused);
        return from >= 0 && from + step >= 0 && from + step < stops.Count && stops[from + step].Focus();
    }

    private int IndexOf(DependencyObject element) =>
        ContainerFromElement(element) is WorkListItem { DataContext: RowHolder holder } ? _holders.IndexOf(holder) : -1;

    private WorkListItem? ContainerOf(RowHolder holder) => ItemContainerGenerator.ContainerFromItem(holder) as WorkListItem;

    private static IEnumerable<ButtonBase> ButtonsOf(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            foreach (var button in child is ButtonBase { IsVisible: true, IsEnabled: true } own ? [own] : ButtonsOf(child))
            {
                yield return button;
            }
        }
    }

    private void Select()
    {
        _isUpdating = true;
        SelectedItem = _holders.FirstOrDefault(h => h.Row is IOpenableRow { Shows: not RightSideKind.None });
        _isUpdating = false;
    }

    private void Update()
    {
        var at = IsKeyboardFocusWithin && Keyboard.FocusedElement is DependencyObject focused ? IndexOf(focused) : -1;
        var held = at >= 0 ? _holders[at] : null;

        // Two rows of one name are a mistake of the page, but not one to end the app for: the second gets a new control.
        var known = new Dictionary<string, RowHolder>(StringComparer.Ordinal);
        foreach (var holder in _holders)
        {
            known.TryAdd(holder.Row.AutomationId, holder);
        }

        var holders = new List<RowHolder>();
        foreach (var row in Rows ?? [])
        {
            if (known.Remove(row.AutomationId, out var holder))
            {
                holder.Row = row;
            }
            else
            {
                holder = new RowHolder(row);
            }

            holders.Add(holder);
        }

        _isUpdating = true;
        Collections.Sync(_holders, holders);
        _isUpdating = false;
        Select();
        if (held is not null)
        {
            // The row of a new task goes when its workspace has one: that is the same row for the developer.
            if (!holders.Contains(held))
            {
                held = holders.Find(h => h.Row is WorkspaceRowViewModel { FormerAutomationId: { } former } && former == held.Row.AutomationId) ?? held;
            }

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => RestoreFocus(held, at));
        }
    }

    // The row that had the focus moved, or it or its button is gone: the focus stays on it, else on the row in its place.
    private void RestoreFocus(RowHolder held, int at)
    {
        if (Keyboard.FocusedElement is UIElement { IsVisible: true, IsEnabled: true } and not Window && !ReferenceEquals(Keyboard.FocusedElement, this))
        {
            return;
        }

        if (ContainerOf(held) is { } item && (item.Focusable ? (UIElement)item : ButtonsOf(item).FirstOrDefault())?.Focus() == true)
        {
            return;
        }

        if (_holders.Count > 0)
        {
            MoveFocus(Math.Min(at, _holders.Count - 1) - 1, 1);
        }
    }
}

/// <summary>
/// One item of a <see cref="WorkListBox"/>. A click anywhere on a row opens it; it does not select it by itself, because the
/// app may first have to go to another repository.
/// </summary>
public class WorkListItem : ListBoxItem
{
    private bool _isPressed;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        e.Handled = true;
        _isPressed = Focusable && Focus();
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_isPressed && DataContext is RowHolder holder)
        {
            _isPressed = false;
            (ItemsControl.ItemsControlFromItemContainer(this) as WorkListBox)?.Open(holder);
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _isPressed = false;
    }
}

/// <summary>The place of a row in a <see cref="WorkListBox"/>: it stays while the row's content changes.</summary>
public sealed partial class RowHolder(IListRow row) : ObservableObject
{
    [ObservableProperty]
    private IListRow _row = row;

    /// <summary>UI Automation names the row's list item by this.</summary>
    public override string ToString() => Row.AccessibleName;
}
