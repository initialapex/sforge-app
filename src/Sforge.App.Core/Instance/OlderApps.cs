namespace Sforge.App.Core.Instance;

/// <summary>
/// Finds the apps before 0.6.0 that use the same data folder: they have no pipe, so <see cref="AppInstance"/> does not
/// meet them (find-old-app decision). Call it only while this app holds that pipe.
/// </summary>
/// <param name="ownId">The process id of this app.</param>
/// <param name="userProfile">Gives the data folder of an app that was started without <c>--data-dir</c>.</param>
public sealed class OlderApps(IAppProcesses processes, int ownId, string userProfile)
{
    /// <summary>How long a found app must stay: a development build can have a pipe and a low version, and be about to end.</summary>
    public TimeSpan Settle { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>How long the older apps get to end.</summary>
    public TimeSpan EndLimit { get; init; } = TimeSpan.FromSeconds(60);

    /// <param name="endOlder">Asks the developer whether to end the older apps, in which that many conversations are open.</param>
    /// <returns>True when no older app uses the folder any more; false when the developer keeps it.</returns>
    /// <exception cref="TimeoutException">An older app was asked to end and still runs.</exception>
    public Task<bool> ClearAsync(string dataRoot, Func<int, Task<bool>> endOlder, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException($"{processes} {ownId} {userProfile}");
}
