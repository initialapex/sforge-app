using System.Diagnostics;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Instance;

/// <summary>
/// Finds the apps before 0.6.0 that use the same data folder: they have no pipe, so <see cref="AppInstance"/> does not
/// meet them (find-old-app decision). Call it only while this app holds that pipe.
/// </summary>
/// <param name="ownId">The process id of this app.</param>
/// <param name="userProfile">Gives the data folder of an app that was started without <c>--data-dir</c>.</param>
public sealed class OlderApps(IAppProcesses processes, int ownId, string userProfile)
{
    // The first version with the pipe of AppInstance.
    private const string FirstWithPipe = "0.6.0";

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    /// <summary>How long a found app must stay: a development build can have a pipe and a low version, and be about to end.</summary>
    public TimeSpan Settle { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>How long the older apps get to end.</summary>
    public TimeSpan EndLimit { get; init; } = TimeSpan.FromSeconds(60);

    /// <param name="endOlder">Asks the developer whether to end the older apps, in which that many conversations are open.</param>
    /// <returns>True when no older app uses the folder any more; false when the developer keeps it.</returns>
    /// <exception cref="TimeoutException">An older app was asked to end and still runs.</exception>
    public async Task<bool> ClearAsync(string dataRoot, Func<int, Task<bool>> endOlder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(endOlder);
        var folder = AppInstance.FolderKeyOf(dataRoot);
        int[] older = [.. processes.List().Where(p => IsOlderAppOf(folder, p)).Select(p => p.Id)];
        if (older.Length == 0)
        {
            return true;
        }

        await Task.Delay(Settle, cancellationToken).ConfigureAwait(false);
        older = [.. older.Where(processes.IsRunning)];
        if (older.Length == 0)
        {
            return true;
        }

        if (!await endOlder(ConversationsOf(older)).ConfigureAwait(false))
        {
            return false;
        }

        // Each request waits for the app's windows to answer: off this thread, and side by side.
        var waited = Stopwatch.StartNew();
        var requests = Task.WhenAll(older.Select(id => Task.Run(() => processes.RequestEnd(id), cancellationToken)));
        while (older.Any(processes.IsRunning))
        {
            if (waited.Elapsed > EndLimit)
            {
                throw new TimeoutException("An older sforge-app was asked to end and still runs.");
            }

            await Task.Delay(Pause, cancellationToken).ConfigureAwait(false);
        }

        await requests.ConfigureAwait(false);
        return true;
    }

    // What cannot be read or understood is no older app: better no question than ending the wrong process.
    private bool IsOlderAppOf(string folder, AppProcess process)
    {
        if (process.Id == ownId
            || process.Arguments is not { } arguments
            || IsPermissionTool(arguments)
            || AppVersion.Compare(process.Version, null) <= 0
            || AppVersion.Compare(process.Version, FirstWithPipe) >= 0)
        {
            return false;
        }

        // Relative to that app's working directory, which is not known here.
        if (arguments.Zip(arguments.Skip(1)).Any(pair => pair.First == "--data-dir" && !Path.IsPathFullyQualified(pair.Second)))
        {
            return false;
        }

        try
        {
            return AppInstance.FolderKeyOf(AppOptions.Parse(arguments, userProfile).DataRoot) == folder;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    // Each open conversation has one permission tool, which carries the pipe name of its app.
    private int ConversationsOf(int[] apps)
    {
        var pipes = apps.Select(PermissionBroker.PipeNameFor).ToHashSet(StringComparer.Ordinal);
        return processes.List().Count(p => p.Arguments is { } arguments
            && IsPermissionTool(arguments)
            && arguments.Zip(arguments.Skip(1)).Any(pair => pair.First == "--pipe" && pipes.Contains(pair.Second)));
    }

    private static bool IsPermissionTool(IReadOnlyList<string> arguments) => arguments.Contains(PermissionMcpServer.ModeArgument, StringComparer.Ordinal);
}
