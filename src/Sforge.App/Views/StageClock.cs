using System.Windows;
using Sforge.App.Services;

namespace Sforge.App.Views;

/// <summary>
/// The one timer of the figures (figure-frames decision): it draws them <see cref="FramesPerSecond"/> times a second, and
/// not at all while nobody can see the stage, no figure moves, or Windows' animation effects are off.
/// </summary>
public sealed class StageClock : IDisposable
{
    public const int FramesPerSecond = 15;

    /// <summary>The clock of a window, for every view in it.</summary>
    public static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached(
        "Of", typeof(StageClock), typeof(StageClock), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    private static readonly TimeSpan Frame = TimeSpan.FromSeconds(1.0 / FramesPerSecond);

    private readonly TimeProvider _time;
    private readonly IMotionPreference _motion;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly ITimer _timer;
    private readonly long _start;
    private Action? _draw;
    private int _isPosted;

    public StageClock(TimeProvider time, IMotionPreference motion)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(motion);
        (_time, _motion) = (time, motion);
        _start = time.GetTimestamp();
        _timer = time.CreateTimer(_ => Post(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>How often the moving figures were drawn since the app started.</summary>
    public int Frames { get; private set; }

    /// <summary>Whether Windows plays animations now.</summary>
    public bool IsMotionOn => _motion.AnimationsEnabled;

    /// <summary>The time of the movements, in seconds.</summary>
    public double Now => _time.GetElapsedTime(_start).TotalSeconds;

    public static StageClock? GetOf(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (StageClock?)element.GetValue(OfProperty);
    }

    public static void SetOf(DependencyObject element, StageClock? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(OfProperty, value);
    }

    /// <summary>Calls <paramref name="draw"/> for every frame until <see cref="Stop"/>, or until the animation effects go off.</summary>
    public void Run(Action draw)
    {
        if (_draw is null && IsMotionOn)
        {
            _timer.Change(Frame, Frame);
            _draw = draw;
        }
    }

    public void Stop()
    {
        if (_draw is not null)
        {
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _draw = null;
        }
    }

    public void Dispose() => _timer.Dispose();

    // A busy window draws one frame late, and not all that it missed.
    private void Post()
    {
        if (Interlocked.Exchange(ref _isPosted, 1) == 0)
        {
            if (_context is null)
            {
                Draw();
            }
            else
            {
                _context.Post(_ => Draw(), null);
            }
        }
    }

    private void Draw()
    {
        Volatile.Write(ref _isPosted, 0);
        if (_draw is not { } draw)
        {
            return;
        }

        if (!IsMotionOn)
        {
            // Whoever draws shows the figures at rest, and starts the clock again with the next change.
            Stop();
            draw();
            return;
        }

        Frames++;
        draw();
    }
}
