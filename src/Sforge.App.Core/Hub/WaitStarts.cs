using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;

namespace Sforge.App.Core.Hub;

/// <summary>From here on the hub follows since when each question and manual case waits.</summary>
public sealed record WaitStartsKept(DateTimeOffset At) : HubInput(At);

/// <summary>
/// When the open questions and manual cases began to wait, by repository, workspace, and <see cref="WaitStartsReducer"/>'s
/// name of the matter. It holds the repositories that are not open too, so that writing it loses none.
/// </summary>
public sealed record WaitStartsRestored(
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, DateTimeOffset>>> Starts, DateTimeOffset At) : HubInput(At);

/// <summary>Follows what waits in every workspace from one snapshot to the next (question-start decision).</summary>
/// <remarks>
/// A question that another one locks, and a manual case before verification, do not wait yet: they start when they do.
/// </remarks>
public static class WaitStartsReducer
{
    private static readonly ImmutableDictionary<string, DateTimeOffset> None = ImmutableDictionary.Create<string, DateTimeOffset>(StringComparer.Ordinal);

    internal static ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<string, DateTimeOffset>>> Empty { get; } =
        ImmutableDictionary.Create<string, ImmutableDictionary<string, ImmutableDictionary<string, DateTimeOffset>>>(RepositoryPaths.Comparer);

    /// <summary>When the matter began to wait; null when it was there before the app first read the workspace.</summary>
    public static DateTimeOffset? QuestionStart(HubState state, string workspaceId, string slug) => StartOf(state, workspaceId, Question(slug));

    /// <summary>As <see cref="QuestionStart"/>, for a manual case.</summary>
    public static DateTimeOffset? CaseStart(HubState state, string workspaceId, string caseId) => StartOf(state, workspaceId, Case(caseId));

    /// <summary><paramref name="after"/> with the starts of what appeared since <paramref name="before"/> and without those of what left.</summary>
    internal static HubState Follow(HubState before, HubState after, DateTimeOffset at)
    {
        // Most inputs are pieces of a conversation and touch none of these.
        if (after.WaitStarts is not { } starts
            || (ReferenceEquals(before.Workspaces, after.Workspaces) && ReferenceEquals(before.Details, after.Details) && ReferenceEquals(before.Others, after.Others)))
        {
            return after;
        }

        foreach (var repository in Repositories(after))
        {
            var now = after.In(repository)!;
            var then = before.In(repository);
            if (!now.Loaded || (then is { Loaded: true } && ReferenceEquals(then.Workspaces, now.Workspaces) && ReferenceEquals(then.Details, now.Details)))
            {
                continue;
            }

            var kept = OfRepository(starts, repository);
            kept = kept.RemoveRange(kept.Keys.Where(id => !now.Workspaces.Any(w => w.Id == id)));
            foreach (var workspace in now.Workspaces.DistinctBy(w => w.Id))
            {
                if (Matters(now, workspace) is not { } waits)
                {
                    continue;
                }

                var own = kept.GetValueOrDefault(workspace.Id, None);
                own = own.RemoveRange(own.Keys.Where(m => !waits.Contains(m)));

                // Of the first read nobody knows how long its matters were there.
                if (then?.Workspaces.FirstOrDefault(w => w.Id == workspace.Id) is { } old && Matters(then, old) is { } waited)
                {
                    own = own.AddRange(waits.Where(m => !waited.Contains(m)).Select(m => KeyValuePair.Create(m, at)));
                }

                kept = With(kept, workspace.Id, own);
            }

            starts = With(starts, repository, kept);
        }

        return ReferenceEquals(starts, after.WaitStarts) ? after : after with { WaitStarts = starts };
    }

    /// <summary>
    /// Adds what the file holds. The workspaces may have been read before it: what waits there keeps a start of its own, and
    /// what does not wait any more takes none.
    /// </summary>
    internal static HubState Restore(HubState state, WaitStartsRestored restored)
    {
        var starts = state.WaitStarts ?? Empty;
        foreach (var (repository, workspaces) in restored.Starts)
        {
            var now = state.In(repository);
            var kept = OfRepository(starts, repository);
            foreach (var (id, matters) in workspaces)
            {
                var workspace = now?.Workspaces.FirstOrDefault(w => w.Id == id);
                if (now is { Loaded: true } && workspace is null)
                {
                    continue;
                }

                var waits = workspace is null ? null : Matters(now!, workspace);
                var own = kept.GetValueOrDefault(id, None);
                kept = With(kept, id, own.AddRange(matters.Where(m => !own.ContainsKey(m.Key) && waits?.Contains(m.Key) != false)));
            }

            starts = With(starts, repository, kept);
        }

        return state with { WaitStarts = starts };
    }

    private static IEnumerable<string> Repositories(HubState state) =>
        state.RepositoryPath is { } current ? state.Others.Keys.Prepend(current) : state.Others.Keys;

    // What waits in the workspace, also while a sent answer is on its way; null while its req was never read, which says nothing.
    private static HashSet<string>? Matters(HubState state, WorkspaceInfo workspace) =>
        state.Details.GetValueOrDefault(workspace.Id) is { Req: { } req } detail
            ? [.. WorkspaceAttention.Unlocked(req).Select(o => Question(o.Name)), .. WorkspaceAttention.ManualCasesToCheck(workspace.Phase, detail).Select(Case)]
            : null;

    private static string Question(string slug) => "open:" + slug;

    private static string Case(string id) => "case:" + id;

    private static DateTimeOffset? StartOf(HubState state, string workspaceId, string matter)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state is { RepositoryPath: { } repository, WaitStarts: { } starts }
            && OfRepository(starts, repository).GetValueOrDefault(workspaceId, None).TryGetValue(matter, out var at)
                ? at
                : null;
    }

    private static ImmutableDictionary<string, ImmutableDictionary<string, DateTimeOffset>> OfRepository(
        ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<string, DateTimeOffset>>> starts, string repository) =>
        starts.GetValueOrDefault(repository, ImmutableDictionary.Create<string, ImmutableDictionary<string, DateTimeOffset>>(StringComparer.Ordinal));

    // An unchanged value gives the same dictionary back, so a new one means something to write.
    private static ImmutableDictionary<string, ImmutableDictionary<string, T>> With<T>(
        ImmutableDictionary<string, ImmutableDictionary<string, T>> all, string key, ImmutableDictionary<string, T> value) =>
        value.IsEmpty ? all.Remove(key) : all.SetItem(key, value);
}

/// <summary>
/// Keeps when the app saw each open question and manual case begin to wait, in the data folder (question-start decision).
/// What was there when the app first read a workspace has no start.
/// </summary>
/// <remarks>As in <see cref="SessionHistory"/>, every file access runs on one ordered queue, off the hub's thread.</remarks>
public sealed class WaitStarts : IDisposable
{
    private readonly ForgeHub _hub;
    private readonly string _path;
    private readonly object _gate = new();
    private Task _queue = Task.CompletedTask;

    // Of the hub's thread only. Nothing is written before the file was read: that would lose what it holds.
    private bool _isRestored;
    private object? _written;

    public WaitStarts(ForgeHub hub, string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(dataRoot);
        _hub = hub;
        _path = Path.Combine(dataRoot, "wait-starts.json");
        hub.Changed += OnHubChanged;
        hub.Apply(new WaitStartsKept(DateTimeOffset.UtcNow));
        Enqueue(() => _hub.Apply(new WaitStartsRestored(Read(), DateTimeOffset.UtcNow)));
    }

    /// <summary>Completes when everything the hub raised so far is written or restored.</summary>
    public async Task FlushAsync()
    {
        // The restore may have something to write itself.
        for (var queue = Queue(); ; queue = Queue())
        {
            await queue.ConfigureAwait(false);
            if (queue == Queue())
            {
                return;
            }
        }
    }

    public void Dispose() => _hub.Changed -= OnHubChanged;

    private Task Queue()
    {
        lock (_gate)
        {
            return _queue;
        }
    }

    private void OnHubChanged(object? sender, HubChangedEventArgs e)
    {
        _isRestored |= e.Input is WaitStartsRestored;
        var starts = e.State.WaitStarts;
        if (_isRestored && starts is not null && !ReferenceEquals(starts, _written))
        {
            _written = starts;
            Enqueue(() => Write(starts));
        }
    }

    private void Enqueue(Action work)
    {
        lock (_gate)
        {
            _queue = _queue.ContinueWith(_ => Run(work), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    // The times are a convenience: a full disk or a file in use loses one, never what waits.
    private static void Run(Action work)
    {
        try
        {
            work();
        }
        catch (Exception e)
        {
            Trace.TraceWarning($"The start times of what waits could not be kept: {e.Message}");
        }
    }

    private Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, DateTimeOffset>>> Read()
    {
        var starts = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, DateTimeOffset>>>(RepositoryPaths.Comparer);
        if (!File.Exists(_path))
        {
            return starts;
        }

        try
        {
            var file = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, Dictionary<string, DateTimeOffset>?>?>>(File.ReadAllText(_path));
            foreach (var (repository, workspaces) in file ?? [])
            {
                starts[repository] = (workspaces ?? []).Where(w => w.Value is not null)
                    .ToDictionary(w => w.Key, w => (IReadOnlyDictionary<string, DateTimeOffset>)w.Value!, StringComparer.Ordinal);
            }
        }
        catch (JsonException e)
        {
            // A broken file says nothing: the next write replaces it.
            Trace.TraceWarning($"{_path} is broken: {e.Message}");
        }

        return starts;
    }

    // Beside the file, then in its place, so an end of the app in between leaves the old file whole.
    private void Write(object starts)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(starts, starts.GetType()));
        File.Move(temp, _path, overwrite: true);
    }
}
