using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// A list of rows that open something, as one Tab stop: the arrows, Home and End move between the rows, and Enter presses
/// the one with the focus. The first button of the item template is the row. A row may show more buttons, its actions:
/// Right goes through them and Left back, and the other keys move between the rows from there too. A list in the row is on
/// that way as well; the other keys scroll it. The keys in the card of an expanded row are the card's: Tab goes from the row
/// into it, through its controls, and then out of the list; Shift+Tab goes back to the row.
/// </summary>
public sealed class RowList : KeptItemsControl
{
    public RowList() => KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Once);

    /// <summary>The row that has the keyboard focus, on itself or on one of its actions; null when none has.</summary>
    public IListRow? FocusedRow => FocusedIndex() is >= 0 and var at ? Holders[at].Row : null;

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
        if (!e.Handled && e.Key == Key.Tab && at >= 0)
        {
            e.Handled = e.KeyboardDevice.Modifiers switch
            {
                ModifierKeys.None => InPlaceCard.Around(e.OriginalSource) is null && CardAt(at)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)) == true,
                ModifierKeys.Shift => InPlaceCard.Around(e.OriginalSource) is { } card && (card.MoveBack() || ButtonAt(at)?.Focus() == true),
                _ => false,
            };
            return;
        }

        if (e.Handled || at < 0 || Keyboard.Modifiers != ModifierKeys.None || InPlaceCard.Around(e.OriginalSource) is not null)
        {
            return;
        }

        // Through the row and its actions; past them, Left and Right move between the rows.
        if (e.Key is Key.Left or Key.Right)
        {
            Control[] stops = [.. ButtonsAt(at).Take(1), .. StopsAt(at).Skip(1).Where(IsStop)];
            var next = Array.FindIndex(stops, s => s.IsKeyboardFocusWithin) + (e.Key == Key.Right ? 1 : -1);
            if (next >= 0 && next < stops.Length)
            {
                e.Handled = true;
                stops[next].Focus();
                return;
            }
        }

        if (StopsAt(at).Any(s => s is ListBox { IsKeyboardFocusWithin: true }))
        {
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

    // A row that moved lost the focus on the way, and one that is gone took it along: the row now in its place gets it.
    // An action of a row that is still there gets it back. One that is off while it runs leaves it on the row, and one that
    // made way for another, such as the answers to its question, gives it to the first of them.
    protected override void RestoreFocus(RowHolder focused, int at, Button? button, IReadOnlyCollection<Button> shown)
    {
        var action = ReferenceEquals(button, shown.FirstOrDefault()) ? null : button;
        if (IsFocusAlive(action))
        {
            return;
        }

        var stays = Holders.ToList().IndexOf(focused);
        if (!FocusRow(stays >= 0 ? stays : Math.Min(at, Holders.Count - 1)))
        {
            LoseFocus(string.Empty);
        }
        else if (action is not null && stays >= 0)
        {
            var actions = ActionsAt(stays).ToList();
            (actions.Contains(action) ? action : action.IsVisible ? null : actions.FirstOrDefault())?.Focus();
        }
    }

    private Button? ButtonAt(int index) => ButtonsAt(index).FirstOrDefault();

    private InPlaceCard? CardAt(int index) =>
        ItemContainerGenerator.ContainerFromIndex(index) is { } container ? InPlaceCard.Below(container) : null;

    private IEnumerable<Button> ActionsAt(int index) => ButtonsAt(index).Skip(1).Where(IsStop);

    // An ItemsControl has no automation peer of its own, so UI Automation would not see the list.
    private sealed class RowListAutomationPeer(RowList owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;

        protected override string GetClassNameCore() => nameof(RowList);
    }
}
