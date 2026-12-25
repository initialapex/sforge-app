using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// Holds a countdown while the pointer or the keyboard focus is on the element that shows it: the bar of the card, the
/// banner, or 復原 of a row (undo-on-leave). It goes on when they leave, and also when the element goes with them on it.
/// </summary>
public static class CountdownArea
{
    public static readonly DependencyProperty CountdownProperty = DependencyProperty.RegisterAttached(
        "Countdown", typeof(CountdownViewModel), typeof(CountdownArea), new PropertyMetadata(null, OnCountdownChanged));

    private static readonly DependencyProperty AreaProperty = DependencyProperty.RegisterAttached(
        "Area", typeof(Area), typeof(CountdownArea));

    // A list that is built anew shows the same countdown on a new element before the old one goes, and both name the same
    // place to the hub: it is held while any of them is.
    private static readonly ConditionalWeakTable<CountdownViewModel, HashSet<Area>> Holders = [];

    public static CountdownViewModel? GetCountdown(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (CountdownViewModel?)element.GetValue(CountdownProperty);
    }

    public static void SetCountdown(DependencyObject element, CountdownViewModel? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(CountdownProperty, value);
    }

    private static void OnCountdownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        if (element.GetValue(AreaProperty) is not Area area)
        {
            element.SetValue(AreaProperty, area = new Area(element));
        }

        area.Update();
    }

    private sealed class Area
    {
        private readonly FrameworkElement _element;
        private CountdownViewModel? _held;
        private bool _hasPointer;
        private bool _isPending;

        public Area(FrameworkElement element)
        {
            _element = element;
            element.MouseEnter += (_, _) => Point(true);
            element.MouseLeave += (_, _) => Point(false);
            element.IsKeyboardFocusWithinChanged += (_, _) => Update();
            element.IsVisibleChanged += (_, _) => Point(_hasPointer && element.IsVisible);
            element.Unloaded += (_, _) => Point(false);
        }

        private void Point(bool isOn)
        {
            _hasPointer = isOn;
            Update();
        }

        // The element can change while the hub raises a change, and a hold is a change of its own: it waits for its turn.
        public void Update()
        {
            if (!_isPending)
            {
                _isPending = true;
                _element.Dispatcher.BeginInvoke(DispatcherPriority.Input, Apply);
            }
        }

        private void Apply()
        {
            _isPending = false;
            var shown = GetCountdown(_element);
            var wanted = shown is { IsRunning: true } && _element.IsVisible && (_hasPointer || _element.IsKeyboardFocusWithin) ? shown : null;
            if (ReferenceEquals(wanted, _held))
            {
                return;
            }

            var before = _held;
            _held = wanted;
            Change(before, holders => holders.Remove(this));
            Change(wanted, holders => holders.Add(this));
        }

        private static void Change(CountdownViewModel? countdown, Action<HashSet<Area>> change)
        {
            if (countdown is not null)
            {
                var holders = Holders.GetOrCreateValue(countdown);
                change(holders);
                countdown.Hold(holders.Count > 0);
            }
        }
    }
}
