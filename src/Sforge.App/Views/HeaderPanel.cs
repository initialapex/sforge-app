using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sforge.App.Views;

/// <summary>
/// The head of the detail page, from top to bottom: the header, which scrolls when it has too little room, the tab strip,
/// which never does (mockup-v2), and the review bar of 規格, which scrolls too. It keeps the card within half the window and
/// within the room above the tab strip, so that the row that sends stays in sight.
/// </summary>
public sealed class HeaderPanel : Panel
{
    // A lower card would show its title and what sends, and nothing between them.
    private const double LeastCardHeight = 190;

    /// <summary>The card whose height the panel limits; it is in the header.</summary>
    internal WaitCard? Card { get; set; }

    /// <summary>The room that the page keeps for the tab below, which is part of the window too.</summary>
    public double RoomBelow { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (header, tabs, bar) = (InternalChildren[0], InternalChildren[1], InternalChildren[2]);
        var free = new Size(availableSize.Width, double.PositiveInfinity);
        tabs.Measure(free);
        bar.Measure(free);
        header.Measure(free);
        var room = Math.Max(0, availableSize.Height - tabs.DesiredSize.Height);
        if (Card is { } card && !double.IsInfinity(room))
        {
            var others = header.DesiredSize.Height - card.CardHeight + bar.DesiredSize.Height;
            var limit = Math.Max(LeastCardHeight, Math.Min((availableSize.Height + RoomBelow) / 2, room - others));
            if (card.Limit(limit))
            {
                for (DependencyObject? at = card.Limited; at is UIElement element && !ReferenceEquals(at, this); at = VisualTreeHelper.GetParent(at))
                {
                    element.InvalidateMeasure();
                }

                header.Measure(free);
            }
        }

        // Too little room for both: each has half of it, and what one does not need goes to the other.
        if (header.DesiredSize.Height + bar.DesiredSize.Height > room)
        {
            header.Measure(new Size(availableSize.Width, Math.Max(room / 2, room - bar.DesiredSize.Height)));
            bar.Measure(new Size(availableSize.Width, Math.Max(0, room - header.DesiredSize.Height)));
        }

        return new Size(
            InternalChildren.Cast<UIElement>().Max(c => c.DesiredSize.Width),
            InternalChildren.Cast<UIElement>().Sum(c => c.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var top = 0d;
        foreach (UIElement child in InternalChildren)
        {
            child.Arrange(new Rect(0, top, finalSize.Width, child.DesiredSize.Height));
            top += child.DesiredSize.Height;
        }

        return finalSize;
    }
}
