using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Sforge.App.Views;

/// <summary>Buttons in reading order that wrap; every line ends at the right edge, where a WrapPanel starts each at the left.</summary>
public sealed class ActionsWrapPanel : WrapPanel
{
    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        var buttons = InternalChildren.OfType<FrameworkElement>().Select(b => (Button: b, Slot: LayoutInformation.GetLayoutSlot(b)));
        foreach (var line in buttons.GroupBy(b => b.Slot.Top).ToList())
        {
            var room = size.Width - line.Max(b => b.Slot.Right);
            foreach (var (button, slot) in line)
            {
                button.Arrange(Rect.Offset(slot, room, 0));
            }
        }

        return size;
    }
}
