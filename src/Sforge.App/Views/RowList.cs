using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// A list of rows that open something, as one Tab stop: the arrows, Home and End move between the rows, and Enter presses
/// the one with the focus. The item template is bound to a <see cref="RowHolder"/>; its first button is the row. A row may
/// show a second button beside it: Right moves to it and Left back, and the other keys move between the rows from there too.
/// </summary>
/// <remarks>
/// The overview derives new rows on every change of the hub. A row with the same AutomationId keeps its control, so the
/// focus and the scroll position stay, which an ItemsSource of new records would lose.
/// </remarks>
public sealed class RowList : ItemsControl
{
    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
        nameof(Rows), typeof(IEnumerable<IOverviewRow>), typeof(RowList), new PropertyMetadata(null, (d, _) => ((RowList)d).Update()));

    private readonly ObservableCollection<RowHolder> _holders = [];

    public RowList()
    {
        Focusable = false;
        IsTabStop = false;
        ItemsSource = _holders;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Once);
    }

    /// <summary>The row with the keyboard focus was the last one: the list has none to give it to.</summary>
    public event EventHandler? FocusLost;

    public IEnumerable<IOverviewRow>? Rows
    {
        get => (IEnumerable<IOverviewRow>?)GetValue(RowsProperty);
        set => SetValue(RowsProperty, value);
    }

    /// <summary>Focuses the row at <paramref name="index"/>; false when there is none.</summary>
    public bool FocusRow(int index)
    {
        if (index < 0 || index >= Items.Count)
        {
            return false;
        }

        UpdateLayout();
        return ButtonAt(index)?.Focus() == true;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RowListAutomationPeer(this);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var at = FocusedIndex();
        if (e.Handled || at < 0 || Keyboard.Modifiers != ModifierKeys.None)
        {
            return;
        }

        // Between the row and its second button; without one, Left and Right move between the rows.
        var second = SecondButtonAt(at);
        var isOnSecond = second is { IsKeyboardFocused: true };
        if (second is not null && e.Key == (isOnSecond ? Key.Left : Key.Right))
        {
            e.Handled = true;
            (isOnSecond ? ButtonAt(at) : second)?.Focus();
            return;
        }

        int? to = e.Key switch
        {
            Key.Down or Key.Right => at + 1,
            Key.Up or Key.Left => at - 1,
            Key.Home => 0,
            Key.End => Items.Count - 1,
            _ => null,
        };
        if (to is not { } index)
        {
            return;
        }

        // Past the ends nothing moves; the page must not scroll away from the focused row either.
        e.Handled = true;
        if (FocusRow(index))
        {
            ButtonAt(index)?.BringIntoView();
        }
    }

    private void Update()
    {
        var at = FocusedIndex();
        var focused = at >= 0 ? _holders[at] : null;
        var isOnSecond = at >= 0 && SecondButtonAt(at) is { IsKeyboardFocused: true };

        // Two rows of one name are a mistake of the page, but not one to end the app for: the second gets a new control.
        var known = new Dictionary<string, RowHolder>(StringComparer.Ordinal);
        foreach (var shown in _holders)
        {
            known.TryAdd(shown.Row.AutomationId, shown);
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

            holder.IsFirst = holders.Count == 0;
            holders.Add(holder);
        }

        Collections.Sync(_holders, holders);
        if (focused is not null)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => RestoreFocus(focused, at, isOnSecond));
        }
    }

    // A row that moved lost the focus on the way, and one that is gone took it along: the row now in its place gets it.
    // The second button of a row that is still there gets it back, or the row when that button is gone.
    private void RestoreFocus(RowHolder focused, int at, bool isOnSecond)
    {
        if (Keyboard.FocusedElement is UIElement { IsVisible: true } and not Window)
        {
            return;
        }

        var stays = _holders.IndexOf(focused);
        if (!FocusRow(stays >= 0 ? stays : Math.Min(at, _holders.Count - 1)))
        {
            FocusLost?.Invoke(this, EventArgs.Empty);
        }
        else if (isOnSecond && stays >= 0)
        {
            SecondButtonAt(stays)?.Focus();
        }
    }

    private int FocusedIndex()
    {
        if (!IsKeyboardFocusWithin)
        {
            return -1;
        }

        for (var i = 0; i < _holders.Count; i++)
        {
            if (ItemContainerGenerator.ContainerFromIndex(i) is UIElement { IsKeyboardFocusWithin: true })
            {
                return i;
            }
        }

        return -1;
    }

    private Button? ButtonAt(int index) => ButtonsAt(index).FirstOrDefault();

    private Button? SecondButtonAt(int index) => ButtonsAt(index).Skip(1).FirstOrDefault(b => b.IsVisible);

    private IEnumerable<Button> ButtonsAt(int index) =>
        ItemContainerGenerator.ContainerFromIndex(index) is { } container ? FindButtons(container) : [];

    private static IEnumerable<Button> FindButtons(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            foreach (var button in child is Button found ? [found] : FindButtons(child))
            {
                yield return button;
            }
        }
    }

    // An ItemsControl has no automation peer of its own, so UI Automation would not see the list.
    private sealed class RowListAutomationPeer(RowList owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;

        protected override string GetClassNameCore() => nameof(RowList);
    }
}

/// <summary>The place of a row in a <see cref="RowList"/>: it stays while the row's content changes.</summary>
public sealed partial class RowHolder(IOverviewRow row) : ObservableObject
{
    [ObservableProperty]
    private IOverviewRow _row = row;

    /// <summary>The first row has no line above it.</summary>
    [ObservableProperty]
    private bool _isFirst;

    /// <summary>UI Automation names the row's list item by this.</summary>
    public override string ToString() => Row.AccessibleName;
}
