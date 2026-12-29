using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Groups;

/// <summary>
/// Follows one repository with the same sources as the current one (group-feeds decision), on a hub of its own, and
/// hands what they read to the app's hub as <see cref="RepositoryRead"/>.
/// </summary>
public sealed class RepositoryFeed : IRepositoryFeed
{
    private const string NoExe = "No sforge.exe was found for this repository.";

    private readonly ForgeHub _hub;
    private readonly string _repository;
    private readonly Func<CancellationToken, Task<string?>> _findExe;
    private readonly TimeProvider _time;

    // Without a context, so its changes come on the threads that read; the app's hub brings them to the UI thread.
    private readonly ForgeHub _own = new(null);
    private readonly WorkspaceDetailSource _details;
    private readonly WorkspaceSource _workspaces;
    private readonly MergeSource _merges;

    // These are written by the handler of _own only, which runs for one input at a time.
    private bool _mergesChecked;
    private HubState? _sent;

    // The ends of the repository that _own has heard of, counted on from the app's hub: a read handed on with fewer than
    // the app's hub knows is late there (ended-event decision).
    private volatile int _ends;

    private volatile bool _following;
    private volatile bool _disposed;

    /// <param name="findExe">Finds the sforge.exe of the repository; null when there is none.</param>
    /// <param name="watcher">The feed's own: it watches one repository, and goes with the feed.</param>
    /// <param name="foreground">Whether the app is in front; null counts as always in front.</param>
    public RepositoryFeed(
        ForgeHub hub,
        string repository,
        Func<CancellationToken, Task<string?>> findExe,
        IProcessRunner runner,
        IRepositoryWatcher watcher,
        TimeProvider time,
        IAppForeground? foreground = null)
    {
        _hub = hub;
        _repository = repository;
        _findExe = findExe;
        _time = time;
        _details = new WorkspaceDetailSource(_own, runner, watcher, time);
        _workspaces = new WorkspaceSource(_own, runner, watcher, time, _details, foreground);
        _merges = new MergeSource(_own, runner, time);
        _own.Changed += OnRead;
        _ends = hub.State.In(repository)?.Ends ?? 0;
        hub.Changed += OnHubChanged;
    }

    // Finding the exe may ask git and claude, and the watcher reads the disk: none of it on the caller's thread.
    public Task OpenAsync(CancellationToken cancellationToken = default) =>
        _disposed ? Task.CompletedTask : Task.Run(() => FollowAsync(cancellationToken), cancellationToken);

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!_following)
        {
            await OpenAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        await _workspaces.RefreshAsync(cancellationToken).ConfigureAwait(false);

        // It fetches, for up to a minute: the list that the developer asked for does not wait for it.
        _ = _merges.CheckAsync(CancellationToken.None);
    }

    public void Dispose()
    {
        _disposed = true;
        _hub.Changed -= OnHubChanged;
        _own.Changed -= OnRead;
        _merges.Dispose();
        _workspaces.Dispose();
        _details.Dispose();
    }

    private async Task FollowAsync(CancellationToken cancellationToken)
    {
        string? exe = null;
        var error = NoExe;
        try
        {
            exe = await _findExe(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            error = e.Message;
        }

        if (_disposed)
        {
            return;
        }

        if (exe is null)
        {
            Hand(HubState.Empty with { Error = error });
            return;
        }

        try
        {
            var listed = _workspaces.OpenAsync(_repository, exe, cancellationToken);
            _following = true;
            await _merges.OpenAsync(_repository, cancellationToken).ConfigureAwait(false);
            await listed.ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // The app left the group while the feed started.
        }
    }

    // Not on the thread of the app's hub, which may hold its lock here: a read holds the lock of _own while it waits for that.
    private void OnHubChanged(object? sender, HubChangedEventArgs e)
    {
        if (e.Input is WorkspaceEnded ended && RepositoryPaths.Same(ended.Repository, _repository))
        {
            _ = Task.Run(() => _own.Apply(ended));
        }
    }

    // Nothing to tell before the first list has ended, nor of an input that changed none of the parts that are handed on,
    // such as the start of a list.
    private void OnRead(object? sender, HubChangedEventArgs e)
    {
        var state = e.State;
        var checkedNow = e.Input is MergesChecked && !_mergesChecked;
        _mergesChecked |= checkedNow;
        var endedNow = e.Input is WorkspaceEnded;
        if (endedNow)
        {
            _ends++;
        }

        if (!state.Loaded && state.Error is null)
        {
            return;
        }

        // After an end the state is handed on in any case: the app's hub dropped what came between.
        if (!checkedNow && !endedNow && _sent is { } sent
            && ReferenceEquals(sent.Workspaces, state.Workspaces)
            && ReferenceEquals(sent.Details, state.Details)
            && sent.Merged.SequenceEqual(state.Merged)
            && (sent.Loaded, sent.RefreshedAt, sent.Error) == (state.Loaded, state.RefreshedAt, state.Error))
        {
            return;
        }

        _sent = state;
        Hand(state);
    }

    private void Hand(HubState state)
    {
        if (!_disposed)
        {
            _hub.Apply(new RepositoryRead(
                _repository, state.Workspaces, state.Loaded, state.RefreshedAt, state.Error, state.Details,
                _mergesChecked ? state.Merged : null, _time.GetUtcNow())
            {
                Ends = _ends,
            });
        }
    }
}
