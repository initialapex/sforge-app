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
/// show more buttons, its actions: Right goes through them and Left back, and the other keys move between the rows from
/// there too.
/// </summary>
/// <remarks>
/// The overview derives new rows on every change of the hub. A row with the same AutomationId keeps its control, so the
/// focus and the scroll position stay, which an ItemsSource of new records would lose.
/// </remarks>
public sealed class RowList : ItemsControl
{
    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
        nameof(Rows), typeof(IEnumerable<IOverviewRow>), typeof(RowList), new PropertyMetadata(null, (d, _) => ((RowList)d).Update()));

    private static readonly DependencyPropertyKey IsNarrowPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsNarrow), typeof(bool), typeof(RowList), new PropertyMetadata(false));

    public static readonly DependencyProperty IsNarrowProperty = IsNarrowPropertyKey.DependencyProperty;

    /// <summary>The width up to which a row has no room for its actions beside its text.</summary>
    private const double NarrowUpTo = 700;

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

    /// <summary>True while the list is so narrow that the actions of a row go below its text.</summary>
    public bool IsNarrow => (bool)GetValue(IsNarrowProperty);

    /// <summary>The row that has the keyboard focus, on itself or on one of its actions; null when none has.</summary>
    public IOverviewRow? FocusedRow => FocusedIndex() is >= 0 and var at ? _holders[at].Row : null;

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

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        SetValue(IsNarrowPropertyKey, sizeInfo.NewSize.Width <= NarrowUpTo);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var at = FocusedIndex();
        if (e.Handled || at < 0 || Keyboard.Modifiers != ModifierKeys.None)
        {
            return;
        }

        // Through the row and its actions; past them, Left and Right move between the rows.
        if (e.Key is Key.Left or Key.Right)
        {
            Button[] stops = [.. ButtonsAt(at).Take(1), .. ActionsAt(at)];
            var next = Array.FindIndex(stops, b => b.IsKeyboardFocused) + (e.Key == Key.Right ? 1 : -1);
            if (next >= 0 && next < stops.Length)
            {
                e.Handled = true;
                stops[next].Focus();
                return;
            }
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
        var action = at < 0 ? null : ActionsAt(at).FirstOrDefault(b => b.IsKeyboardFocused);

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
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => RestoreFocus(focused, at, action));
        }
    }

    // A row that moved lost the focus on the way, and one that is gone took it along: the row now in its place gets it.
    // An action of a row that is still there gets it back. One that is off while it runs leaves it on the row, and one that
    // made way for another, such as the answers to its question, gives it to the first of them.
    private void RestoreFocus(RowHolder focused, int at, Button? action)
    {
        if (Keyboard.FocusedElement is UIElement { IsVisible: true, IsEnabled: true } and not Window && (action is null || action.IsKeyboardFocused))
        {
            return;
        }

        var stays = _holders.IndexOf(focused);
        if (!FocusRow(stays >= 0 ? stays : Math.Min(at, _holders.Count - 1)))
        {
            FocusLost?.Invoke(this, EventArgs.Empty);
        }
        else if (action is not null && stays >= 0)
        {
            var actions = ActionsAt(stays).ToList();
            (actions.Contains(action) ? action : action.IsVisible ? null : actions.FirstOrDefault())?.Focus();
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

    private IEnumerable<Button> ActionsAt(int index) => ButtonsAt(index).Skip(1).Where(b => b is { IsVisible: true, IsEnabled: true });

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
