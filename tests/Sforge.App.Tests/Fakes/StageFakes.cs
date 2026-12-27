using Sforge.App.Core.Chat;

namespace Sforge.App.Tests.Fakes;

/// <summary>The transcripts of sessions that the app did not start: a test adds what an agent wrote.</summary>
public sealed class FakeTranscriptReader : ITranscriptReader
{
    private readonly object _gate = new();
    private readonly Dictionary<string, List<TimedEvent>> _added = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _read = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The agent of the session did this; the first call makes its file.</summary>
    public void Add(string sessionId, params TimedEvent[] events)
    {
        lock (_gate)
        {
            if (!_added.TryGetValue(sessionId, out var added))
            {
                _added[sessionId] = added = [];
            }

            added.AddRange(events);
        }
    }

    public TranscriptPart? ReadNew(string sessionId)
    {
        lock (_gate)
        {
            if (!_added.TryGetValue(sessionId, out var added))
            {
                return null;
            }

            TimedEvent[] events = [.. added];
            added.Clear();
            return new TranscriptPart(events, _read.Add(sessionId), IsCut: false);
        }
    }
}

/// <summary>The output files of background commands, by path; one that is not there was deleted.</summary>
public sealed class FakeCommandOutput : ICommandOutputReader
{
    public Dictionary<string, CommandOutput> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public CommandOutput Read(string path) => Files.GetValueOrDefault(path) ?? new CommandOutput(null, false);
}

/// <summary>Records the sessions that were stopped.</summary>
public sealed class FakeRoleStopper : IRoleStopper
{
    public List<string> Stopped { get; } = [];

    /// <summary>When set, a stop fails with it.</summary>
    public string? Error { get; set; }

    public Task StopAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        Stopped.Add(sessionId);
        return Error is { } reason ? Task.FromException(new StopTaskException(reason)) : Task.CompletedTask;
    }
}
