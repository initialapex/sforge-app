using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Sforge.App.ViewModels;

namespace Sforge.App.Views.Stage;

/// <summary>
/// The figures side by side, the lead first (stage.crowd): when there are more than there is room for, those that matter
/// most stay and the last place says how many are left out. One Tab stop, with the arrow keys inside (stage.keys).
/// </summary>
public sealed class FigureStage : Panel
{
    private const double LeastPlace = 118;
    private const double WidestPlace = 270;

    // A narrower place has no room for a bubble of its own.
    private const double BubblePlace = 150;

    public static readonly DependencyProperty FiguresProperty = DependencyProperty.Register(
        nameof(Figures), typeof(IReadOnlyList<StageFigureViewModel>), typeof(FigureStage), new PropertyMetadata(null, (d, _) => ((FigureStage)d).Update(isLive: true)));

    /// <summary>Whose figures these are: those of another workspace do not walk in.</summary>
    public static readonly DependencyProperty SubjectProperty = DependencyProperty.Register(
        nameof(Subject), typeof(string), typeof(FigureStage), new PropertyMetadata(null, (d, _) => ((FigureStage)d).Clear()));

    /// <summary>True for the lower stage, which has no room for bubbles.</summary>
    public static readonly DependencyProperty IsLowProperty = DependencyProperty.Register(
        nameof(IsLow), typeof(bool), typeof(FigureStage), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private readonly List<StageFigure> _shown = [];
    private readonly StageMore _more = new();
    private Window? _window;
    private int _order;

    public FigureStage()
    {
        ClipToBounds = true;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Once);
        _more.Click += (_, _) => (DataContext as StageViewModel)?.OpenListCommand.Execute(null);
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged)
            {
                Update(isLive: false);
            }
        };
        IsVisibleChanged += (_, _) => Update(isLive: false);
        Loaded += (_, _) => Watch(Window.GetWindow(this));
        Unloaded += (_, _) => Watch(null);
    }

    public IReadOnlyList<StageFigureViewModel>? Figures
    {
        get => (IReadOnlyList<StageFigureViewModel>?)GetValue(FiguresProperty);
        set => SetValue(FiguresProperty, value);
    }

    public string? Subject
    {
        get => (string?)GetValue(SubjectProperty);
        set => SetValue(SubjectProperty, value);
    }

    public bool IsLow
    {
        get => (bool)GetValue(IsLowProperty);
        set => SetValue(IsLowProperty, value);
    }

    private StageClock? Clock => StageClock.GetOf(this);

    /// <summary>Everything that has a place, from left to right.</summary>
    internal List<Button> Places => [.. _shown, .. HasMore ? (Button[])[_more] : []];

    private bool HasMore => Children.Contains(_more);

    /// <summary>The figure that asks hops, when the developer may not have seen it begin.</summary>
    public void Pop()
    {
        if (Clock is { IsMotionOn: true } clock && _shown.Find(f => f.View.Look == FigureLook.Need) is { } asks)
        {
            asks.Pop(clock.Now);
            Animate();
        }
    }

    private void Watch(Window? window)
    {
        _window?.StateChanged -= OnWindowStateChanged;
        _window = window;
        _window?.StateChanged += OnWindowStateChanged;
        Animate();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) => Animate();

    private void Clear()
    {
        Clock?.Stop();
        Children.Clear();
        _shown.Clear();
    }

    // isLive: something happened in front of the developer, who sees it as a movement.
    private void Update(bool isLive)
    {
        if (!IsVisible || ActualWidth <= 0)
        {
            Clock?.Stop();
            Rest();
            return;
        }

        var figures = Figures ?? [];
        double? now = isLive && _shown.Count > 0 && Clock is { IsMotionOn: true } clock ? clock.Now : null;
        var places = Math.Max(3, (int)(ActualWidth / LeastPlace));
        var hidden = 0;
        if (figures.Count > places)
        {
            var picked = figures.OrderBy(Rank).Take(places - 1).ToHashSet();
            hidden = figures.Count - picked.Count;
            figures = [.. figures.Where(picked.Contains)];
        }

        var before = Children.OfType<StageFigure>().Where(f => !f.IsLeaving).ToDictionary(f => f.View.Id, f => f.TranslatePoint(default, this).X);
        var placesBefore = Places;
        var focused = placesBefore.FindIndex(p => p.IsKeyboardFocused);
        foreach (var gone in _shown.Where(s => !figures.Any(f => f.Id == s.View.Id)).ToList())
        {
            _shown.Remove(gone);
            if (now is { } at)
            {
                gone.Leave(ActualWidth, at);
            }
            else
            {
                Children.Remove(gone);
            }
        }

        List<StageFigure> next = [];
        foreach (var figure in figures)
        {
            var shown = _shown.Find(s => s.View.Id == figure.Id);
            if (shown is null)
            {
                shown = new StageFigure(figure);
                shown.Click += OnFigureClick;
            }

            shown.Show(figure, ++_order, now);
            next.Add(shown);
        }

        _shown.Clear();
        _shown.AddRange(next);
        Fill(hidden);
        if (now is { } start)
        {
            Walk(before, start);
        }
        else
        {
            Rest();
        }

        if (focused >= 0 && Places is { Count: > 0 } left && !left.Contains(placesBefore[focused]))
        {
            // The figure that has the focus goes: its neighbour gets it. WPF itself takes it from the figure only later.
            left[Math.Min(focused, left.Count - 1)].Focus();
        }

        InvalidateMeasure();
        Animate();
    }

    // The children in the order of the Tab key: from left to right, then those that leave.
    private void Fill(int hidden)
    {
        if (hidden > 0 && DataContext is StageViewModel stage)
        {
            _more.Show(hidden, stage.MoreText(hidden), stage.MoreListText);
        }

        List<UIElement> wanted = [.. _shown, .. hidden > 0 ? (UIElement[])[_more] : [], .. Children.OfType<StageFigure>().Where(f => f.IsLeaving)];
        if (!wanted.SequenceEqual(Children.Cast<UIElement>()))
        {
            for (var i = Children.Count - 1; i >= 0; i--)
            {
                if (!wanted.Contains(Children[i]))
                {
                    Children.RemoveAt(i);
                }
            }

            for (var i = 0; i < wanted.Count; i++)
            {
                if (i < Children.Count && ReferenceEquals(Children[i], wanted[i]))
                {
                    continue;
                }

                Children.Remove(wanted[i]);
                Children.Insert(i, wanted[i]);
            }
        }
    }

    private void Walk(Dictionary<string, double> before, double now)
    {
        var (first, width) = Row(ActualWidth);
        for (var i = 0; i < _shown.Count; i++)
        {
            var to = first + (i * width);
            var isNew = !before.TryGetValue(_shown[i].View.Id, out var from);
            if (isNew || Math.Abs(from - to) > 1)
            {
                _shown[i].WalkFrom((isNew ? ActualWidth * 1.05 : from) - to, now, isNew);
            }
        }
    }

    private static int Rank(StageFigureViewModel figure) =>
        figure.Look == FigureLook.Need ? 0 : figure.Id == Core.Hub.AgentStage.LeadId ? 1 : figure.Look == FigureLook.Stale ? 2 : 3;

    // The left end of the first place, and the width of each.
    private (double Left, double Width) Row(double stageWidth)
    {
        var count = Places.Count;
        var width = count == 0 ? 0 : Math.Min(stageWidth / count, WidestPlace);
        return ((stageWidth - (width * count)) / 2, width);
    }

    // ---------- movements ----------

    private void Animate()
    {
        if (Clock is not { } clock)
        {
            Draw(null);
        }
        else if (IsVisible && _window is { WindowState: not WindowState.Minimized } && clock.IsMotionOn && Children.OfType<StageFigure>().Any(f => f.Moves))
        {
            Draw(clock.Now);
            clock.Run(OnFrame);
        }
        else
        {
            clock.Stop();
            Rest();
        }
    }

    private void OnFrame()
    {
        if (Clock is not { IsMotionOn: true } clock)
        {
            Rest();
            return;
        }

        Draw(clock.Now);
        if (Children.OfType<StageFigure>().Any(f => f.HasLeft))
        {
            RemoveGone();
        }

        if (!Children.OfType<StageFigure>().Any(f => f.Moves))
        {
            clock.Stop();
        }
    }

    private void Draw(double? now)
    {
        foreach (var figure in Children.OfType<StageFigure>())
        {
            figure.Draw(now);
        }
    }

    private void Rest()
    {
        foreach (var figure in Children.OfType<StageFigure>())
        {
            figure.Rest();
            figure.Draw(null);
        }

        RemoveGone();
    }

    private void RemoveGone()
    {
        foreach (var figure in Children.OfType<StageFigure>().Where(f => f.HasLeft).ToList())
        {
            Children.Remove(figure);
        }
    }

    // ---------- layout ----------

    // Everything that depends on the width of a place is said before a figure is measured: what changes only while it is
    // arranged keeps the size that it had.
    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height);
        var places = Places;
        var (_, width) = Row(size.Width);
        var isTight = width < BubblePlace;

        // Too tight for everybody: only the one that asks, else the last one that spoke, keeps its bubble.
        var chief = _shown.Find(f => f.View.Look == FigureLook.Need)
            ?? _shown.Where(f => f.View is { Speech: not null, Look: not FigureLook.Stale }).MaxBy(f => f.SaidAt)
            ?? _shown.FirstOrDefault();
        for (var i = 0; i < places.Count; i++)
        {
            if (places[i] is StageFigure figure)
            {
                figure.Turn = i < places.Count / 2.0 ? 24 : -24;
                figure.Fit(width, size.Width, isTight, !IsLow && figure.View.Speech is not null && (!isTight || figure == chief));
            }

            places[i].Measure(new Size(width, availableSize.Height));
        }

        foreach (var leaving in Children.OfType<StageFigure>().Where(f => f.IsLeaving))
        {
            leaving.Measure(new Size(leaving.LastPlace.Width, availableSize.Height));
        }

        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var places = Places;
        var (left, width) = Row(finalSize.Width);
        for (var i = 0; i < places.Count; i++)
        {
            var at = left + (i * width);
            (places[i] as StageFigure)?.Place(at, width, finalSize.Width);
            places[i].Arrange(new Rect(at, 0, width, finalSize.Height));
        }

        foreach (var leaving in Children.OfType<StageFigure>().Where(f => f.IsLeaving))
        {
            leaving.Arrange(new Rect(leaving.LastPlace.Left, 0, leaving.LastPlace.Width, finalSize.Height));
        }

        return finalSize;
    }

    // ---------- keys ----------

    private void OnFigureClick(object sender, RoutedEventArgs e) =>
        (DataContext as StageViewModel)?.PressAgentCommand.Execute(((StageFigure)sender).View.Id);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var places = Places;
        var at = places.FindIndex(p => p.IsKeyboardFocused);
        int? to = e.Key switch
        {
            Key.Right => at + 1,
            Key.Left => at - 1,
            Key.Home => 0,
            Key.End => places.Count - 1,
            _ => null,
        };
        if (at >= 0 && to is { } next)
        {
            places[Math.Clamp(next, 0, places.Count - 1)].Focus();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }
}
