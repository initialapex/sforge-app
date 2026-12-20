using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Groups;

/// <summary>
/// Follows one repository with the same sources as the current one (group-feeds decision), on a hub of its own, and
/// hands what they read to <paramref name="hub"/> as <see cref="RepositoryRead"/>.
/// </summary>
/// <param name="findExe">Finds the sforge.exe of the repository; null when there is none.</param>
public sealed class RepositoryFeed(
    ForgeHub hub,
    string repository,
    Func<CancellationToken, Task<string?>> findExe,
    IProcessRunner runner,
    IRepositoryWatcher watcher,
    TimeProvider time) : IRepositoryFeed
{
    public Task OpenAsync(CancellationToken cancellationToken = default) =>
        throw new NotImplementedException($"{hub} {repository} {findExe} {runner} {watcher} {time}");

    public Task RefreshAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public void Dispose()
    {
    }
}
