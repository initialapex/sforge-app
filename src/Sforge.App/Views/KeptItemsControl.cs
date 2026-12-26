using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>A list that keeps the control of a row while the page derives new rows. The item template is bound to a <see cref="RowHolder"/>.</summary>
/// <remarks>
/// The pages derive new rows on every change of the hub. A row with the same AutomationId keeps its control, so the
/// focus and the scroll position stay, which an ItemsSource of new records would lose. Such a list may hold another one in
/// its template; each takes care of the focus on its own rows.
/// </remarks>
public class KeptItemsControl : ItemsControl
{
    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
        nameof(Rows), typeof(IEnumerable<IListRow>), typeof(KeptItemsControl), new PropertyMetadata(null, (d, _) => ((KeptItemsControl)d).Update()));

    private static readonly DependencyPropertyKey IsNarrowPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsNarrow), typeof(bool), typeof(KeptItemsControl), new PropertyMetadata(false));

    public static readonly DependencyProperty IsNarrowProperty = IsNarrowPropertyKey.DependencyProperty;

    private static readonly DependencyPropertyKey IsCompactPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsCompact), typeof(bool), typeof(KeptItemsControl), new PropertyMetadata(false));

    public static readonly DependencyProperty IsCompactProperty = IsCompactPropertyKey.DependencyProperty;

    private static readonly DependencyPropertyKey IsTightPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsTight), typeof(bool), typeof(KeptItemsControl), new PropertyMetadata(false));

    public static readonly DependencyProperty IsTightProperty = IsTightPropertyKey.DependencyProperty;

    /// <summary>The width up to which a row of three actions leaves its text no room.</summary>
    private const double TightUpTo = 860;

    private static readonly DependencyPropertyKey IsSlimPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsSlim), typeof(bool), typeof(KeptItemsControl), new PropertyMetadata(false));

    public static readonly DependencyProperty IsSlimProperty = IsSlimPropertyKey.DependencyProperty;

    /// <summary>The width up to which the two buttons that every workspace has leave its text no room.</summary>
    private const double SlimUpTo = 720;

    /// <summary>The width up to which not even the state has room beside the text.</summary>
    private const double CompactUpTo = 460;

    // How often something else decided where the focus goes: a list that still had to give it back does not then.
    private static int _moves;

    private readonly ObservableCollection<RowHolder> _holders = [];

    // What had the focus last, when it is in the card of a row, and whether that row is one of this list. An element that has
    // just gone from its card is around nothing any more.
    private (IInputElement Element, bool IsOwn)? _inCard;

    public KeptItemsControl()
    {
        Focusable = false;
        IsTabStop = false;
        ItemsSource = _holders;
    }

    /// <summary>The row with the keyboard focus is gone, and the list has none to give it to.</summary>
    public event EventHandler<RowFocusLostEventArgs>? FocusLost;

    public IEnumerable<IListRow>? Rows
    {
        get => (IEnumerable<IListRow>?)GetValue(RowsProperty);
        set => SetValue(RowsProperty, value);
    }

    /// <summary>The width up to which a row has no room for its actions beside its text.</summary>
    public double NarrowUpTo { get; set; } = 700;

    /// <summary>True while the list is so narrow that the actions of a row go below its text.</summary>
    public bool IsNarrow => (bool)GetValue(IsNarrowProperty);

    /// <summary>True while a row has room for two actions beside its text, but not for the three of a failed agent.</summary>
    public bool IsTight => (bool)GetValue(IsTightProperty);

    /// <summary>True while also the buttons that every workspace has go below the text.</summary>
    public bool IsSlim => (bool)GetValue(IsSlimProperty);

    /// <summary>True while everything of a row goes below its text: a small window with the chat panel open.</summary>
    public bool IsCompact => (bool)GetValue(IsCompactProperty);

    protected IReadOnlyList<RowHolder> Holders => _holders;

    /// <summary>The focus has gone where it belongs after the last change of the rows.</summary>
    internal static void DropRestores() => _moves++;

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        _inCard = InPlaceCard.Around(e.NewFocus) is { } card ? (e.NewFocus, ReferenceEquals(ListOf(card), this)) : null;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        SetValue(IsNarrowPropertyKey, sizeInfo.NewSize.Width <= NarrowUpTo);
        SetValue(IsTightPropertyKey, sizeInfo.NewSize.Width <= TightUpTo);
        SetValue(IsSlimPropertyKey, sizeInfo.NewSize.Width <= SlimUpTo);
        SetValue(IsCompactPropertyKey, sizeInfo.NewSize.Width <= CompactUpTo);
    }

    /// <summary>
    /// The rows changed while <paramref name="button"/> of <paramref name="focused"/>, then at <paramref name="at"/>, had
    /// the focus: it gets it back. When it is off or hidden, a button that made way for it, such as the answers to its
    /// question, takes it, else the row's first one. <paramref name="shown"/> are the row's buttons before the change.
    /// </summary>
    protected virtual void RestoreFocus(RowHolder focused, int at, Button? button, IReadOnlyCollection<Button> shown)
    {
        if (IsFocusAlive(button))
        {
            return;
        }

        var stays = _holders.IndexOf(focused);
        var id = button is null ? string.Empty : AutomationProperties.GetAutomationId(button);
        var stops = stays < 0 ? [] : ButtonsAt(stays).Where(IsStop).ToList();
        var next = stops.Find(b => id.Length > 0 && AutomationProperties.GetAutomationId(b) == id)
            ?? stops.Find(b => !shown.Contains(b))
            ?? stops.FirstOrDefault();
        if (next?.Focus() != true)
        {
            LoseFocus(id);
        }
    }

    protected void LoseFocus(string buttonId) => FocusLost?.Invoke(this, new RowFocusLostEventArgs(buttonId));

    /// <summary>True when the focus is on something that can take a key; <paramref name="button"/> is where it should be.</summary>
    protected static bool IsFocusAlive(Button? button) =>
        Keyboard.FocusedElement is UIElement { IsVisible: true, IsEnabled: true } and not Window && (button is null || button.IsKeyboardFocused);

    protected static bool IsStop(Control control) => control is { IsVisible: true, IsEnabled: true, Focusable: true };

    protected int FocusedIndex()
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

    protected IEnumerable<Button> ButtonsAt(int index) =>
        StopsAt(index).OfType<Button>();

    /// <summary>The buttons of the row, and the lists in it that scroll on their own; not those of its card.</summary>
    protected IEnumerable<Control> StopsAt(int index) =>
        ItemContainerGenerator.ContainerFromIndex(index) is { } container ? FindStops(container) : [];

    private void Update()
    {
        var at = FocusedIndex();
        var focused = at >= 0 ? _holders[at] : null;
        var shown = at < 0 ? [] : ButtonsAt(at).Where(b => b.IsVisible).ToList();
        var button = shown.Find(b => b.IsKeyboardFocused);
        var inCard = _inCard is var (element, isOwnCard) && ReferenceEquals(element, Keyboard.FocusedElement) ? isOwnCard : (bool?)null;
        var isOwn = button is null || ReferenceEquals(ListOf(button), this);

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

            holder.IsFirst = holders.Count == 0;
            holders.Add(holder);
        }

        Collections.Sync(_holders, holders);

        var moves = _moves;
        if (focused is not null && inCard is { } isMine)
        {
            // The card of an expanded row takes care of its own focus, at Input. What it leaves goes to the row.
            if (isMine)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                {
                    if (moves == _moves && !IsFocusAlive(null))
                    {
                        RestoreFocus(focused, at, null, []);
                    }
                });
            }
        }
        else if (focused is not null && (isOwn || !_holders.Contains(focused)))
        {
            // The list in the row takes care of its own rows while the row is here.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                if (moves == _moves)
                {
                    RestoreFocus(focused, at, button, shown);
                }
            });
        }
    }

    private static KeptItemsControl? ListOf(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is KeptItemsControl list)
            {
                return list;
            }
        }

        return null;
    }

    private static IEnumerable<Control> FindStops(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            foreach (var stop in child is Button or ListBox ? [(Control)child] : child is InPlaceCard ? [] : FindStops(child))
            {
                yield return stop;
            }
        }
    }
}

/// <summary>The AutomationId of the button that had the focus: its row may show again in another list.</summary>
public sealed class RowFocusLostEventArgs(string buttonId) : EventArgs
{
    public string ButtonId { get; } = buttonId;
}

/// <summary>The place of a row in a <see cref="KeptItemsControl"/>: it stays while the row's content changes.</summary>
public sealed partial class RowHolder(IListRow row) : ObservableObject
{
    [ObservableProperty]
    private IListRow _row = row;

    /// <summary>The first row has no line above it.</summary>
    [ObservableProperty]
    private bool _isFirst;

    /// <summary>UI Automation names the row's list item by this.</summary>
    public override string ToString() => Row.AccessibleName;
}
