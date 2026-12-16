using Microsoft.Extensions.Time.Testing;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>
/// A fake clock that tells when code arms one of its timers, so a test advances the time only after a wait has started
/// instead of racing the thread that starts it.
/// </summary>
public sealed class ArmingTimeProvider(DateTimeOffset start) : FakeTimeProvider(start)
{
    private readonly List<(TimeSpan Due, TaskCompletionSource Done)> _waiters = [];

    /// <summary>Completes when a timer is next armed with <paramref name="due"/>; call it before the action that arms it.</summary>
    public Task NextArmed(TimeSpan due)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_waiters)
        {
            _waiters.Add((due, done));
        }

        return done.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        new Timer(this, base.CreateTimer(callback, state, dueTime, period));

    private void OnArmed(TimeSpan due)
    {
        List<TaskCompletionSource> done;
        lock (_waiters)
        {
            done = [.. _waiters.Where(w => w.Due == due).Select(w => w.Done)];
            _waiters.RemoveAll(w => w.Due == due);
        }

        foreach (var waiter in done)
        {
            waiter.TrySetResult();
        }
    }

    private sealed class Timer(ArmingTimeProvider clock, ITimer inner) : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            var changed = inner.Change(dueTime, period);
            clock.OnArmed(dueTime);
            return changed;
        }

        public void Dispose() => inner.Dispose();

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
