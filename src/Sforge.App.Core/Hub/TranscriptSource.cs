using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Hub;

/// <summary>
/// Tells the hub what is new in the transcripts of the sessions that the app did not start (transcript-reader decision):
/// the one being viewed every <see cref="ViewedInterval"/>, the others every <see cref="OtherInterval"/>, and all of them
/// after a new list.
/// </summary>
public sealed class TranscriptSource : IDisposable
{
    public static readonly TimeSpan ViewedInterval = TimeSpan.FromSeconds(0.5);

    public static readonly TimeSpan OtherInterval = TimeSpan.FromSeconds(5);

    private readonly ForgeHub _hub;
    private readonly ITranscriptReader _reader;
    private readonly TimeProvider _time;
    private readonly ITimer _viewedTimer;
    private readonly ITimer _allTimer;
    private readonly object _lock = new();
    private string? _viewed;

    // What to read next: null for nothing, else whether all of them or only the viewed one.
    private bool? _next;
    private bool _reading;
    private bool _disposed;

    public TranscriptSource(ForgeHub hub, ITranscriptReader reader, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _reader = reader;
        _time = time;
        _viewedTimer = time.CreateTimer(_ => Read(all: false), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _allTimer = time.CreateTimer(_ => Read(all: true), null, OtherInterval, OtherInterval);
        hub.Changed += OnHubChanged;
    }

    /// <summary>The listed session whose conversation shows; null when none does.</summary>
    public void View(string? sessionId)
    {
        lock (_lock)
        {
            if (_disposed || string.Equals(_viewed, sessionId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _viewed = sessionId;
            var interval = sessionId is null ? Timeout.InfiniteTimeSpan : ViewedInterval;
            _viewedTimer.Change(interval, interval);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
        }

        _hub.Changed -= OnHubChanged;
        _viewedTimer.Dispose();
        _allTimer.Dispose();
    }

    private void OnHubChanged(object? sender, HubChangedEventArgs e)
    {
        if (e.Input is WorkspacesListed or RepositoryRead)
        {
            Task.Run(() => Read(all: true));
        }
    }

    // One read at a time, so that the parts of a session reach the hub in order; a trigger during a read makes it read once more.
    private void Read(bool all)
    {
        lock (_lock)
        {
            _next = all || _next == true;
            if (_reading || _disposed)
            {
                return;
            }

            _reading = true;
        }

        while (true)
        {
            string? viewed;
            lock (_lock)
            {
                if (_next is not { } next || _disposed)
                {
                    _reading = false;
                    return;
                }

                (all, viewed, _next) = (next, _viewed, null);
            }

            foreach (var id in all ? Listed() : viewed is null ? [] : [viewed])
            {
                ReadOne(id);
            }
        }
    }

    // The sessions that the app did not start, of every repository of the open group.
    private List<string> Listed()
    {
        var state = _hub.State;
        return [.. (state.RepositoryPath is { } current ? state.Others.Keys.Prepend(current) : [])
            .Select(state.In)
            .OfType<HubState>()
            .SelectMany(home => home.Workspaces.SelectMany(w => (w.Sessions ?? Enumerable.Empty<ListedSession>()).Where(s => WorkspaceSessions.IsTerminals(home, w.Id, s))))
            .Select(s => s.Id)
            .OfType<string>()
            .Where(id => id.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private void ReadOne(string id)
    {
        TranscriptPart? part;
        try
        {
            part = _reader.ReadNew(id);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The next read tries again.
            return;
        }

        if (part is { IsFromStart: true } or { Events.Count: > 0 })
        {
            _hub.Apply(new TranscriptRead(id, part, _time.GetUtcNow()));
        }
    }
}
