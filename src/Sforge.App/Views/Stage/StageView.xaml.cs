using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views.Stage;

/// <summary>The block above 內容 and 對話 (shared-stage decision): the status, and the stage with the figures.</summary>
public sealed partial class StageView : UserControl
{
    // The heights of the right side that leave room for a stage with bubbles, and for one without (stage.low-window).
    private const double FullFrom = 600;
    private const double LowFrom = 440;

    private const double NarrowTo = 600;

    public static readonly DependencyProperty AvailableHeightProperty = DependencyProperty.Register(
        nameof(AvailableHeight), typeof(double), typeof(StageView), new PropertyMetadata(double.PositiveInfinity, (d, _) => ((StageView)d).OnRoomChanged()));

    private static readonly DependencyPropertyKey IsNarrowKey = DependencyProperty.RegisterReadOnly(
        nameof(IsNarrow), typeof(bool), typeof(StageView), new PropertyMetadata(false));

    public static readonly DependencyProperty IsNarrowProperty = IsNarrowKey.DependencyProperty;

    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    private Window? _window;
    private StageKind? _announced;

    // What had the focus in here last, with its id and its place among the figures or rows; null once the focus went elsewhere.
    private (UIElement Element, string Id, int Place)? _focused;

    public StageView()
    {
        InitializeComponent();
        QuietActions.TargetOf = id => Shown(this, "agent-" + id);
        QuietActions.FocusFallback = () => TitleFocus.Move(this, "banner");
        SizeChanged += (_, e) => SetValue(IsNarrowKey, e.NewSize.Width <= NarrowTo);
        Sentence.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged)
            {
                FitSentence();
            }
        };
        DataContextChanged += (_, e) =>
        {
            (e.OldValue as StageViewModel)?.PropertyChanged -= OnStageChanged;
            (e.NewValue as StageViewModel)?.PropertyChanged += OnStageChanged;
            OnRoomChanged();
            FitSentence();
        };
        AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(OnClick));
        GotKeyboardFocus += OnFocused;
        IsKeyboardFocusWithinChanged += OnFocusWithinChanged;
        Loaded += (_, _) => Watch(Window.GetWindow(this));
        Unloaded += (_, _) => Watch(null);
    }

    /// <summary>The height of all that this block and what is below it share.</summary>
    public double AvailableHeight
    {
        get => (double)GetValue(AvailableHeightProperty);
        set => SetValue(AvailableHeightProperty, value);
    }

    public bool IsNarrow => (bool)GetValue(IsNarrowProperty);

    private bool IsMotionOn => IsVisible && StageClock.GetOf(this) is { IsMotionOn: true };

    private void Watch(Window? window)
    {
        _window?.Activated -= OnWindowActivated;
        _window = window;
        _window?.Activated += OnWindowActivated;
    }

    private static FrameworkElement? Shown(DependencyObject root, string id)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement { IsVisible: false })
            {
                continue;
            }

            if ((child is FrameworkElement element && AutomationProperties.GetAutomationId(element) == id ? element : Shown(child, id)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // ---------- the focus ----------

    // The figures or the rows, whichever show.
    private List<Button> Places => FigureRow.IsVisible ? FigureRow.Places : List.IsVisible ? [.. RowsOf(RunningList), .. RowsOf(EndedList)] : [];

    private static IEnumerable<Button> RowsOf(ItemsControl list) => Enumerable.Range(0, list.Items.Count)
        .Select(list.ItemContainerGenerator.ContainerFromIndex).Where(c => c is not null && VisualTreeHelper.GetChildrenCount(c) > 0)
        .Select(c => VisualTreeHelper.GetChild(c, 0)).OfType<Button>();

    private void OnFocused(object sender, KeyboardFocusChangedEventArgs e) => _focused = e.NewFocus is UIElement element
        ? (element, AutomationProperties.GetAutomationId(element), Places.FindIndex(p => p == element))
        : null;

    private void OnFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            return;
        }

        if (HasFocusedGone)
        {
            KeepFocusLater();
        }
        else if (_window is { IsActive: true })
        {
            // The developer took it elsewhere. A window that is left gives it back when it is active again.
            _focused = null;
        }
    }

    private bool HasFocusedGone => _focused is { Element: not { IsVisible: true, IsEnabled: true, Focusable: true } };

    // What had the focus goes at any time: with its agent, with the stage, with the list. WPF gives the focus to what is around
    // the page then, and the next Tab would begin at the top of the window. A focus that the developer took elsewhere stays.
    private void KeepFocusLater() => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (_focused is not { } last || !HasFocusedGone || VisualTreeHelper.GetParent(this) is not UIElement { IsVisible: true } || !TitleFocus.HasFallenFrom(this))
        {
            return;
        }

        _focused = null;
        var places = last.Place < 0 ? [] : Places;
        if ((places.Find(p => AutomationProperties.GetAutomationId(p) == last.Id) ?? places.ElementAtOrDefault(Math.Min(last.Place, places.Count - 1)))?.Focus() is not true)
        {
            TitleFocus.Move(_window ?? (DependencyObject)this, "banner");
        }
    });

    private void OnRoomChanged()
    {
        if (AvailableHeight <= 0)
        {
            return;
        }

        List.MaxHeight = Math.Max(60, .35 * AvailableHeight);
        (DataContext as StageViewModel)?.Room = AvailableHeight >= FullFrom ? StageRoom.Full : AvailableHeight >= LowFrom ? StageRoom.Low : StageRoom.None;
    }

    // The last place of the stage opens the list, and goes with the stage: the button that closes the list has the focus.
    private void OnClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is StageMore)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => AgentsLink.Focus());
        }
    }

    // What runs is read whole: it takes a second line. Of a task that has no room there either the end is left out, but not
    // the time after it.
    private void FitSentence()
    {
        if (DataContext is not StageViewModel stage)
        {
            return;
        }

        if (stage.Kind == StageKind.Stopped)
        {
            FitReason(stage.Text);
            return;
        }

        (State.Text, What.Text, Beside.Text) = (stage.StateText, stage.Text, stage.SubText);
        Beside.Visibility = stage.SubText is null ? Visibility.Collapsed : Visibility.Visible;
        if (Sentence.ActualWidth <= 0 || HeightOf(Doing) <= Doing.MaxHeight)
        {
            return;
        }

        var (fits, tooLong) = (0, stage.Text.Length);
        while (tooLong - fits > 1)
        {
            var letters = (fits + tooLong) / 2;
            What.Text = stage.Text[..letters].TrimEnd() + "…";
            (fits, tooLong) = HeightOf(Doing) <= Doing.MaxHeight ? (letters, tooLong) : (fits, letters);
        }

        What.Text = stage.Text[..fits].TrimEnd() + "…";
    }

    // Why the lead stopped, in two lines (three in a narrow window): what has no room goes clause by clause, so that no word
    // is cut.
    private void FitReason(string text)
    {
        if (text.Length <= 2 || Sentence.ActualWidth <= 0)
        {
            return;
        }

        var room = (IsNarrow ? 3 : 2) * Said.LineHeight;
        var clauses = Clause().Matches(text[1..^1]).Select(m => m.Value).ToList();
        Reason.Text = text;
        while (clauses.Count > 1 && HeightOf(Said) > room)
        {
            clauses.RemoveAt(clauses.Count - 1);
            Reason.Text = text[0] + string.Concat(clauses).TrimEnd('，', '。', '；', ',', '.', ';', ' ') + "…" + text[^1];
        }

        Said.MaxHeight = room;
    }

    // How high the text would be with as many lines as it needs.
    private double HeightOf(TextBlock text)
    {
        var most = text.MaxHeight;
        text.MaxHeight = double.PositiveInfinity;
        text.Measure(new Size(Sentence.ActualWidth, double.PositiveInfinity));
        text.MaxHeight = most;
        return text.DesiredSize.Height;
    }

    [GeneratedRegex("[^，。；！？,;.!?]+[，。；！？,;.!? ]*")]
    private static partial Regex Clause();

    // ---------- movements of the sentence ----------

    private void OnStageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(StageViewModel.StateText) or nameof(StageViewModel.Text) or nameof(StageViewModel.SubText)) || sender is not StageViewModel stage)
        {
            return;
        }

        FitSentence();

        // The time beside the sentence changes every minute: that is no news.
        if (e.PropertyName == nameof(StageViewModel.SubText))
        {
            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Background, Announce);
        if (!IsMotionOn)
        {
            return;
        }

        Sentence.BeginAnimation(OpacityProperty, From(0, 1, 160));
        SentenceShift.BeginAnimation(TranslateTransform.YProperty, From(4, 0, 160));
        if (_announced == stage.Kind)
        {
            return;
        }

        switch (_announced = stage.Kind)
        {
            case StageKind.Need:
                FillScale.BeginAnimation(ScaleTransform.ScaleXProperty, From(0, 1, 280));
                Go.BeginAnimation(OpacityProperty, From(0, 1, 320));

                // Once the figure that asks has its place.
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, FigureRow.Pop);
                break;
            case StageKind.Stopped or StageKind.Limit or StageKind.Crashed:
                BarScale.BeginAnimation(ScaleTransform.ScaleYProperty, From(0, 1, 200));
                break;
        }
    }

    private void Announce()
    {
        if (IsVisible && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    // The developer comes back to a change that they could not see.
    private void OnWindowActivated(object? sender, EventArgs e)
    {
        KeepFocusLater();
        if (!IsMotionOn || DataContext is not StageViewModel stage)
        {
            return;
        }

        if (stage.Kind == StageKind.Need)
        {
            FigureRow.Pop();
            Sweep.Width = ActualWidth / 4;
            Sweep.Visibility = Visibility.Visible;
            var sweep = From(-Sweep.Width, ActualWidth, 420);
            sweep.Completed += (_, _) => Sweep.Visibility = Visibility.Collapsed;
            SweepShift.BeginAnimation(TranslateTransform.XProperty, sweep);
        }
        else if (Bar.IsVisible)
        {
            Bar.BeginAnimation(WidthProperty, new DoubleAnimation(4, 10, TimeSpan.FromMilliseconds(160)) { AutoReverse = true, FillBehavior = FillBehavior.Stop });
        }
    }

    // It ends where the element rests, so nothing holds it afterwards.
    private static DoubleAnimation From(double from, double to, int milliseconds) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = Ease, FillBehavior = FillBehavior.Stop };
}
