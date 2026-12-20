using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Groups;

/// <summary>Keeps one repository of the open group current while it is not the app's current repository.</summary>
public interface IRepositoryFeed : IDisposable
{
    Task OpenAsync(CancellationToken cancellationToken = default);

    Task RefreshAsync(CancellationToken cancellationToken = default);
}

/// <summary>The copies an agent that works in a folder may read.</summary>
public interface IReferenceSource
{
    Task<IReadOnlyList<ReferenceCopy>> ForAsync(string workingDirectory, CancellationToken cancellationToken = default);
}

/// <summary>The group that is open in the app, if any.</summary>
public interface IOpenGroup
{
    RepositoryGroup? Current { get; }

    event EventHandler? Changed;

    /// <summary>Opens the group; the hub holds a slice for each of its repositories from now on.</summary>
    void Open(RepositoryGroup group);

    /// <summary>Closes it: the app has one repository again.</summary>
    void Close();

    /// <summary>The app entered <paramref name="repository"/>: the others are followed in the background, this one no longer.</summary>
    void Enter(string repository);

    /// <summary>Lists the followed repositories again.</summary>
    Task RefreshAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Follows the repositories of the open group that are not the app's current one, each with a feed of its own, and
/// tells which copies an agent may read. Used from the UI thread; only <see cref="ForAsync"/> may be called from any.
/// </summary>
public sealed class OpenGroup(ForgeHub hub, Func<string, IRepositoryFeed> createFeed, IReferenceCopies copies, TimeProvider time)
    : IOpenGroup, IReferenceSource, IDisposable
{
    /// <summary>
    /// How long an agent's start waits for the copies. The first copy of a large repository takes longer: it goes on in
    /// the background and the next start has it (reference-never-blocks).
    /// </summary>
    public static readonly TimeSpan PrepareLimit = TimeSpan.FromSeconds(60);

    private readonly Dictionary<string, IRepositoryFeed> _feeds = new(RepositoryPaths.Comparer);
    private volatile RepositoryGroup? _group;

    // The app's current repository, once it entered one of the group.
    private string? _entered;

    public RepositoryGroup? Current => _group;

    public event EventHandler? Changed;

    // The same group again was edited: the app stays in its repository, if that is still one of the group.
    public void Open(RepositoryGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (_group?.Id != group.Id)
        {
            StopFeeds();
            _entered = null;
        }

        if (_entered is { } entered && !Holds(group, entered))
        {
            Close();
            return;
        }

        _group = group;
        hub.Apply(new GroupOpened(group.Folders, time.GetUtcNow()));
        if (_entered is not null)
        {
            Follow(group, _entered);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Close()
    {
        if (_group is null)
        {
            return;
        }

        StopFeeds();
        _group = null;
        _entered = null;
        hub.Apply(new GroupClosed(time.GetUtcNow()));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Enter(string repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        if (_group is not { } group)
        {
            return;
        }

        if (!Holds(group, repository))
        {
            Close();
            return;
        }

        _entered = repository;
        Follow(group, repository);
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default) =>
        Task.WhenAll(_feeds.Values.ToList().Select(f => QuietAsync(() => f.RefreshAsync(cancellationToken))));

    public async Task<IReadOnlyList<ReferenceCopy>> ForAsync(string workingDirectory, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);

        // A folder of the group may lie in another one: the agent works in the inner one.
        if (_group is not { AgentsRead: true } group
            || group.Folders.Where(f => RepositoryPaths.Contains(f, workingDirectory)).MaxBy(f => f.Length) is not { } home)
        {
            return [];
        }

        var prepared = Prepare(group, home);
        try
        {
            await Task.WhenAll(prepared).WaitAsync(PrepareLimit, time, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // The agent starts with the copies that are ready.
        }

        return [.. prepared.Where(p => p.IsCompletedSuccessfully).Select(p => p.Result).OfType<ReferenceCopy>()];
    }

    public void Dispose() => StopFeeds();

    private static bool Holds(RepositoryGroup group, string repository) => group.Folders.Contains(repository, RepositoryPaths.Comparer);

    // Every repository but the current one has a feed; those that stay keep theirs. The copies are made now, so that the
    // first agent does not wait for them.
    private void Follow(RepositoryGroup group, string current)
    {
        var others = group.Folders.Where(f => !RepositoryPaths.Same(f, current)).ToList();
        foreach (var gone in _feeds.Keys.Except(others, RepositoryPaths.Comparer).ToList())
        {
            _feeds.Remove(gone, out var feed);
            feed!.Dispose();
        }

        foreach (var repository in others.Where(r => !_feeds.ContainsKey(r)))
        {
            var feed = createFeed(repository);
            _feeds.Add(repository, feed);
            _ = QuietAsync(() => feed.OpenAsync());
        }

        if (group.AgentsRead)
        {
            Prepare(group, current);
        }
    }

    private void StopFeeds()
    {
        foreach (var feed in _feeds.Values)
        {
            feed.Dispose();
        }

        _feeds.Clear();
    }

    // In the group's order, at the same time, off the caller's thread. A start that is canceled, or does not wait any
    // longer, leaves the work going: the next one uses it. One that fails is null.
    private List<Task<ReferenceCopy?>> Prepare(RepositoryGroup group, string home) =>
        [.. group.Folders.Where(f => !RepositoryPaths.Same(f, home)).Select(f => Task.Run(() => PrepareAsync(f)))];

    private async Task<ReferenceCopy?> PrepareAsync(string repository)
    {
        try
        {
            return await copies.PrepareAsync(repository).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The agent works without this copy.
            return null;
        }
    }

    // A repository that cannot be read says so in its slice; it keeps none of the others from being read.
    private static async Task QuietAsync(Func<Task> read)
    {
        try
        {
            await read().ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }
}
