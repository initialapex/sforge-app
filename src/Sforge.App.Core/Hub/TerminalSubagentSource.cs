using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Hub;

/// <summary>
/// Tells the hub which background subagents run in the sessions the app did not start (terminal-sessions decision):
/// reads the transcripts of the listed workspaces' sessions, of every repository of the open group, after every new list and every <see cref="Interval"/>
/// while a repository is open, off the hub's thread, and applies only the sessions whose list changed.
/// </summary>
public sealed class TerminalSubagentSource : IDisposable
{
    /// <summary>How often the transcripts are read while a repository is open.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly ForgeHub _hub;
    private readonly IClaudeSubagents _subagents;
    private readonly TimeProvider _time;
    private readonly ITimer _timer;
    private readonly object _lock = new();
    private bool _reading;
    private bool _again;
    private bool _disposed;

    public TerminalSubagentSource(ForgeHub hub, IClaudeSubagents subagents, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(subagents);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _subagents = subagents;
        _time = time;
        _timer = time.CreateTimer(_ => Read(), null, Interval, Interval);
        hub.Changed += OnHubChanged;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _hub.Changed -= OnHubChanged;
        _timer.Dispose();
    }

    private void OnHubChanged(object? sender, HubChangedEventArgs e)
    {
        if (e.Input is WorkspacesListed)
        {
            Task.Run(Read);
        }
    }

    // One read at a time; a trigger during a read makes it read once more.
    private void Read()
    {
        lock (_lock)
        {
            if (_disposed || _reading)
            {
                _again = !_disposed;
                return;
            }

            _reading = true;
        }

        while (true)
        {
            ReadOnce();
            lock (_lock)
            {
                if (!_again || _disposed)
                {
                    _reading = false;
                    return;
                }

                _again = false;
            }
        }
    }

    private void ReadOnce()
    {
        var state = _hub.State;
        if (state.RepositoryPath is null)
        {
            return;
        }

        // The listed sessions, and those that had subagents but left the list: they have none any more.
        var listed = state.Workspaces
            .Concat(state.Others.Values.SelectMany(s => s.Workspaces))
            .SelectMany(w => w.Sessions ?? new ListedSessions([]))
            .Select(s => s.Id)
            .OfType<string>()
            .Where(id => id.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var id in listed.Concat(state.TerminalSubagents.Keys.Where(k => !listed.Contains(k))))
        {
            IReadOnlyList<RunningSubagent> running;
            try
            {
                running = listed.Contains(id) ? _subagents.Running(id) : [];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            if (!running.SequenceEqual(state.TerminalSubagents.GetValueOrDefault(id) ?? []))
            {
                _hub.Apply(new TerminalSubagentsRead(id, running, _time.GetUtcNow()));
            }
        }
    }
}
