namespace Sforge.App.Core.Instance;

/// <summary>What a start asks the app to open; both null only shows the window.</summary>
public sealed record LaunchRequest(string? Repo, string? Group);

/// <summary>What became of a start.</summary>
public enum InstanceOutcome
{
    /// <summary>This is the only app of the data folder: it goes on.</summary>
    First,

    /// <summary>The app that runs already took the request: this one ends.</summary>
    HandedOver,

    /// <summary>The developer kept the older version: this one ends.</summary>
    Canceled,
}

/// <summary>
/// Keeps one app per data folder (single-instance decision). A later start hands its request to the app that runs; a
/// newer version first asks whether to end an older one (old-version-running decision).
/// </summary>
public sealed class AppInstance(string dataRoot, string version) : IDisposable
{
    public string DataRoot { get; } = dataRoot;

    public string Version { get; } = version;

    /// <summary>How many agents work in this app, for the question of a newer version.</summary>
    public Func<int> AgentsAtWork { get; set; } = () => 0;

    /// <summary>A later start asked this app to open something; raised on any thread.</summary>
    public event EventHandler<LaunchRequest>? Requested;

    /// <summary>A newer version takes over: this app must end and dispose this object; raised on any thread.</summary>
    public event EventHandler? EndRequested;

    /// <param name="request">What this start opens; it goes to the app that runs, if one does.</param>
    /// <param name="endOlder">Asks the developer whether to end the older version, in which that many agents work.</param>
    public Task<InstanceOutcome> StartAsync(LaunchRequest request, Func<int, Task<bool>> endOlder, CancellationToken cancellationToken = default)
    {
        _ = (Requested, EndRequested);
        throw new NotImplementedException();
    }

    /// <summary>Gives the data folder free for the next start.</summary>
    public void Dispose()
    {
    }
}
