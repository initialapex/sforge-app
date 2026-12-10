using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Hub;

/// <summary>Tells the hub which workspaces in phase pr are merged into the base branch (close-section, merge-source).</summary>
public interface IMergeSource
{
    /// <summary>Opens a repository: checks once when the hub lists a workspace in phase pr, then every 5 minutes while one is.</summary>
    Task OpenAsync(string repository, CancellationToken cancellationToken = default);

    /// <summary>Checks now (window activated); queued behind a check in progress.</summary>
    Task CheckAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs, in the opened repository, <c>git fetch &lt;remote&gt; &lt;base&gt;</c> (GIT_TERMINAL_PROMPT=0, 60 s limit), then for
/// each workspace in phase pr <c>git log --format=%h &lt;branch&gt; --not &lt;base&gt; &lt;remote&gt;/&lt;base&gt;</c>; an empty output
/// marks it merged. Remote and base come from <c>.sforge.json</c> (defaults origin and develop). Checks never
/// overlap; triggers during a check queue one more.
/// </summary>
public sealed class MergeSource : IMergeSource, IDisposable
{
    /// <summary>How often the merges are checked while a workspace is in phase pr.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    /// <summary>The limit of one fetch.</summary>
    public static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(60);

    private readonly ForgeHub _hub;
    private readonly IProcessRunner _runner;
    private readonly TimeProvider _time;

    public MergeSource(ForgeHub hub, IProcessRunner runner, TimeProvider time)
    {
        _hub = hub;
        _runner = runner;
        _time = time;
    }

    public Task OpenAsync(string repository, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task CheckAsync(CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public void Dispose()
    {
        // Nothing to release until the timer and the hub subscription exist.
    }
}
