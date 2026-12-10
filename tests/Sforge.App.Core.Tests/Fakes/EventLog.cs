namespace Sforge.App.Core.Tests.Fakes;

/// <summary>Collects events raised on any thread and lets a test wait for one.</summary>
public sealed class EventLog<T>
{
    private readonly List<T> _events = [];
    private readonly List<(Func<T, bool> Match, TaskCompletionSource<T> Done)> _waiters = [];

    public IReadOnlyList<T> Events
    {
        get
        {
            lock (_events)
            {
                return [.. _events];
            }
        }
    }

    public void Add(T item)
    {
        List<TaskCompletionSource<T>> done = [];
        lock (_events)
        {
            _events.Add(item);
            foreach (var waiter in _waiters.Where(w => w.Match(item)).ToList())
            {
                _waiters.Remove(waiter);
                done.Add(waiter.Done);
            }
        }

        foreach (var tcs in done)
        {
            tcs.TrySetResult(item);
        }
    }

    /// <summary>The first event (already seen or still to come) that matches, or a TimeoutException after <paramref name="timeout"/> (10 s).</summary>
    public Task<TEvent> WaitForAsync<TEvent>(Func<TEvent, bool>? match = null, TimeSpan? timeout = null)
        where TEvent : T
    {
        bool Matches(T e) => e is TEvent typed && (match is null || match(typed));
        TaskCompletionSource<T> tcs;
        lock (_events)
        {
            var seen = _events.FirstOrDefault(Matches);
            if (seen is not null)
            {
                return Task.FromResult((TEvent)seen);
            }

            tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((Matches, tcs));
        }

        return Cast(tcs.Task, timeout ?? TimeSpan.FromSeconds(10));

        static async Task<TEvent> Cast(Task<T> task, TimeSpan wait) => (TEvent)(await task.WaitAsync(wait).ConfigureAwait(false))!;
    }

    /// <summary>Waits until <paramref name="count"/> events of <typeparamref name="TEvent"/> were seen.</summary>
    public async Task<IReadOnlyList<TEvent>> WaitForCountAsync<TEvent>(int count, TimeSpan? timeout = null)
        where TEvent : T
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (DateTime.UtcNow < deadline)
        {
            var found = Events.OfType<TEvent>().ToList();
            if (found.Count >= count)
            {
                return found;
            }

            await Task.Delay(20).ConfigureAwait(false);
        }

        throw new TimeoutException($"Expected {count} {typeof(TEvent).Name} events, saw {Events.OfType<TEvent>().Count()}.");
    }
}
