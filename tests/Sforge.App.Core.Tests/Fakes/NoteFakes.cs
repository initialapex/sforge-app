using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Notes;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>How long a test waits for something the code under test does in the background before it fails.</summary>
public static class Background
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>Fails the test instead of hanging when <paramref name="task"/> does not complete in time.</summary>
    public static Task Within(this Task task) => task.WaitAsync(Timeout);

    /// <inheritdoc cref="Within(Task)"/>
    public static Task<T> Within<T>(this Task<T> task) => task.WaitAsync(Timeout);
}

/// <summary>
/// A note sorter that answers only when the test releases a call. It records every call in order and the most calls
/// that were open at the same time.
/// </summary>
public sealed class FakeNoteSorter : INoteSorter
{
    private readonly object _gate = new();
    private readonly List<SortCall> _calls = [];
    private readonly List<TaskCompletionSource<SortCall>> _arrivals = [];
    private int _open;

    /// <summary>The most calls that were waiting for an answer at the same time.</summary>
    public int MostAtOnce { get; private set; }

    public IReadOnlyList<SortCall> Calls
    {
        get
        {
            lock (_gate)
            {
                return [.. _calls];
            }
        }
    }

    public Task<NoteSorting?> SortAsync(string note, IReadOnlyList<string> projects, CancellationToken cancellationToken = default)
    {
        SortCall call;
        lock (_gate)
        {
            call = new SortCall(note, [.. projects], Closed);
            _calls.Add(call);
            _open++;
            MostAtOnce = Math.Max(MostAtOnce, _open);
            Arrival(_calls.Count - 1).TrySetResult(call);
        }

        return call.Answer;
    }

    /// <summary>Completes when the call with this index (0 = the first) has arrived.</summary>
    public Task<SortCall> CallAsync(int index)
    {
        lock (_gate)
        {
            return Arrival(index).Task.Within();
        }
    }

    private TaskCompletionSource<SortCall> Arrival(int index)
    {
        while (_arrivals.Count <= index)
        {
            _arrivals.Add(new TaskCompletionSource<SortCall>(TaskCreationOptions.RunContinuationsAsynchronously));
        }

        return _arrivals[index];
    }

    private void Closed()
    {
        lock (_gate)
        {
            _open--;
        }
    }
}

/// <summary>One call of <see cref="FakeNoteSorter"/>: what it was given, and the answer the test releases.</summary>
public sealed class SortCall(string note, IReadOnlyList<string> projects, Action closed)
{
    private readonly TaskCompletionSource<NoteSorting?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string Note { get; } = note;

    public IReadOnlyList<string> Projects { get; } = projects;

    internal Task<NoteSorting?> Answer => _answer.Task;

    /// <summary>The sorter answers (null: it could not sort the note).</summary>
    public void Release(NoteSorting? sorting)
    {
        closed();
        _answer.SetResult(sorting);
    }

    /// <summary>The sorter throws.</summary>
    public void Fail(Exception error)
    {
        closed();
        _answer.SetException(error);
    }
}

/// <summary>
/// A claude session for the note sorter: it records its spec, the messages sent and the stops, and lets a test raise
/// its events (a <see cref="SessionEnded"/> also completes it).
/// </summary>
public sealed class FakeSorterSession(ClaudeSessionSpec spec) : IClaudeSession
{
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _stops;

    public ClaudeSessionSpec Spec { get; } = spec;

    public Guid SessionId => Spec.SessionId;

    public event EventHandler<ChatEvent>? EventReceived;

    public Task Completion => _completion.Task;

    /// <summary>When set, <see cref="StartAsync"/> throws it (claude cannot start).</summary>
    public Exception? StartError { get; init; }

    public bool Started { get; private set; }

    /// <summary>The messages sent, in order.</summary>
    public List<string> Sent { get; } = [];

    public int Stops => Volatile.Read(ref _stops);

    public Task StopTaskAsync(string taskId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>Completes when the first message was sent.</summary>
    public Task WhenSent => _sent.Task.Within();

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        Started = true;
        return StartError is null ? Task.CompletedTask : Task.FromException(StartError);
    }

    public Task SendAsync(string text, CancellationToken cancellationToken = default)
    {
        Sent.Add(text);
        _sent.TrySetResult();
        return Task.CompletedTask;
    }

    public Task InterruptAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    // A sort never switches its permission mode.
    public Task SetPermissionModeAsync(PermissionMode mode, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task StopAsync()
    {
        Interlocked.Increment(ref _stops);
        return Task.CompletedTask;
    }

    /// <summary>Raises an event as claude's reader would.</summary>
    public void Raise(ChatEvent e)
    {
        EventReceived?.Invoke(this, e);
        if (e is SessionEnded)
        {
            _completion.TrySetResult();
        }
    }

    /// <summary>Ends the turn with <paramref name="result"/> as claude's result text.</summary>
    public void Answer(string? result, bool isError = false) =>
        Raise(new TurnCompleted(SessionId, isError ? "error_during_execution" : "success", isError, result, 0.001m, 0.001m));
}

/// <summary>Creates <see cref="FakeSorterSession"/>s for <see cref="ClaudeNoteSorter"/> and keeps them in creation order.</summary>
public sealed class FakeSorterSessions
{
    private readonly object _gate = new();
    private readonly List<FakeSorterSession> _created = [];
    private readonly List<TaskCompletionSource<FakeSorterSession>> _arrivals = [];

    /// <summary>When set, the sessions created from now on fail to start with it.</summary>
    public Exception? StartError { get; set; }

    public IReadOnlyList<FakeSorterSession> Created
    {
        get
        {
            lock (_gate)
            {
                return [.. _created];
            }
        }
    }

    public IClaudeSession Create(ClaudeSessionSpec spec)
    {
        var session = new FakeSorterSession(spec) { StartError = StartError };
        lock (_gate)
        {
            _created.Add(session);
            Arrival(_created.Count - 1).TrySetResult(session);
        }

        return session;
    }

    /// <summary>Completes when the session with this index (0 = the first) was created.</summary>
    public Task<FakeSorterSession> CreatedAsync(int index)
    {
        lock (_gate)
        {
            return Arrival(index).Task.Within();
        }
    }

    private TaskCompletionSource<FakeSorterSession> Arrival(int index)
    {
        while (_arrivals.Count <= index)
        {
            _arrivals.Add(new TaskCompletionSource<FakeSorterSession>(TaskCreationOptions.RunContinuationsAsynchronously));
        }

        return _arrivals[index];
    }
}

/// <summary>A fake clock that also tells when the code under test created a timer (so a test advances after it).</summary>
public sealed class TimerWatchingTimeProvider(DateTimeOffset start) : FakeTimeProvider(start)
{
    private readonly TaskCompletionSource _timerCreated = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when a timer with a finite due time was created.</summary>
    public Task WhenTimerCreated => _timerCreated.Task.Within();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        if (dueTime != Timeout.InfiniteTimeSpan)
        {
            _timerCreated.TrySetResult();
        }

        return timer;
    }
}

/// <summary>
/// A fresh notes folder in the temp folder with a <see cref="NoteStore"/> on a fake clock in UTC+8; deleted on dispose.
/// </summary>
public sealed class NotesFolder : IDisposable
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(8);

    public static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("UTC+08 test", Offset, "UTC+08 test", "UTC+08 test");

    public NotesFolder(DateTimeOffset start)
    {
        Directory.CreateDirectory(Folder);
        Time = new FakeTimeProvider(start);
        Time.SetLocalTimeZone(Zone);
        Store = new NoteStore(Folder, Time);
    }

    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "sforge-notes-tests", Guid.NewGuid().ToString("N"));

    public FakeTimeProvider Time { get; }

    public NoteStore Store { get; }

    /// <summary>A local time of the test's time zone.</summary>
    public static DateTimeOffset Local(int month, int day, int hour, int minute) => new(2026, month, day, hour, minute, 0, Offset);

    /// <summary>The path of a project's file.</summary>
    public string FileOf(string fileName) => Path.Combine(Folder, fileName);

    /// <summary>The text of a file of the folder.</summary>
    public string Read(string fileName) => File.ReadAllText(FileOf(fileName));

    /// <summary>The lines of a file of the folder, without line ends.</summary>
    public string[] Lines(string fileName) => Read(fileName).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    /// <summary>Adds a note at <paramref name="at"/> and sorts it at once, as the sorter would.</summary>
    public string Sorted(DateTimeOffset at, string original, string project, NoteCategory category, string text)
    {
        Time.SetUtcNow(at);
        var note = Store.Add(original);
        Store.Sort(note.Id, project, category, text);
        return note.Id;
    }

    /// <summary>The note with this id and its project, read from the files.</summary>
    public (string Project, Note Note) Find(string id)
    {
        foreach (var project in Store.Load())
        {
            foreach (var note in project.Notes)
            {
                if (note.Id == id)
                {
                    return (project.Name, note);
                }
            }
        }

        throw new InvalidOperationException($"The note {id} is not in the store.");
    }

    public void Dispose()
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }
}

/// <summary>Reads the Markdown shape of a notes file.</summary>
public static class NoteLines
{
    /// <summary>The index of the task item line that holds <paramref name="text"/>.</summary>
    public static int ItemIndex(string[] lines, string text) =>
        Array.FindIndex(lines, l => (l.StartsWith("- [ ] ", StringComparison.Ordinal) || l.StartsWith("- [x] ", StringComparison.Ordinal))
            && l.Contains(text, StringComparison.Ordinal));

    /// <summary>The nearest "## " heading above the line at <paramref name="index"/>.</summary>
    public static string? SectionOf(string[] lines, int index)
    {
        for (var i = index - 1; i >= 0; i--)
        {
            if (lines[i].StartsWith("## ", StringComparison.Ordinal))
            {
                return lines[i];
            }
        }

        return null;
    }

    /// <summary>The "## " headings in file order.</summary>
    public static string[] Headings(string[] lines) => [.. lines.Where(l => l.StartsWith("## ", StringComparison.Ordinal))];

    /// <summary>True when an indented quote line "&gt; <paramref name="text"/>" follows the item at <paramref name="item"/>, before the next item.</summary>
    public static bool HasQuoteAfter(string[] lines, int item, string text)
    {
        for (var i = item + 1; i < lines.Length && !lines[i].StartsWith("- [", StringComparison.Ordinal) && !lines[i].StartsWith('#'); i++)
        {
            if (lines[i].StartsWith(' ') && lines[i].TrimStart() == "> " + text)
            {
                return true;
            }
        }

        return false;
    }
}
