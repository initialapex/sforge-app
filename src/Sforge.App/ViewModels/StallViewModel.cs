using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>
/// "N 分鐘沒有動靜" once an agent at work has done nothing for <see cref="Threshold"/> (stall-threshold decision). It is only a
/// hint: nothing waits for the developer because of it.
/// </summary>
public sealed partial class StallViewModel : ObservableObject
{
    public static readonly TimeSpan Threshold = TimeSpan.FromMinutes(10);

    private readonly Func<DateTimeOffset?> _lastActivity;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly ITimer _timer;

    /// <param name="lastActivity">When the agent last did anything; null while none is at work.</param>
    public StallViewModel(Func<DateTimeOffset?> lastActivity, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        _lastActivity = lastActivity;
        _localizer = localizer;
        _time = time;
        _timer = time.CreateTimer(_ => Post(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Null while the agent did something lately, or none is at work.</summary>
    [ObservableProperty]
    private string? _text;

    /// <summary>
    /// Reads the last activity again. It need not be called for each one while <see cref="Text"/> is null: the timer looks
    /// before it says anything.
    /// </summary>
    public void Refresh()
    {
        if (_lastActivity() is not { } at)
        {
            Text = null;
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        var age = _time.GetUtcNow() - at;
        var isStalled = age >= Threshold;
        Text = isStalled ? _localizer.Format("wsBanner.stall", (int)age.TotalMinutes) : null;
        _timer.Change(isStalled ? TimeSpan.FromSeconds(60 - (age.TotalSeconds % 60)) : Threshold - age, Timeout.InfiniteTimeSpan);
    }

    private void Post()
    {
        if (_context is null)
        {
            Refresh();
        }
        else
        {
            _context.Post(_ => Refresh(), null);
        }
    }
}
