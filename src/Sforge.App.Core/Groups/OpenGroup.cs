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
/// tells which copies an agent may read.
/// </summary>
public sealed class OpenGroup(ForgeHub hub, Func<string, IRepositoryFeed> createFeed, IReferenceCopies copies, TimeProvider time)
    : IOpenGroup, IReferenceSource, IDisposable
{
    public RepositoryGroup? Current => null;

    public event EventHandler? Changed;

    public void Open(RepositoryGroup group) => throw new NotImplementedException($"{hub} {createFeed} {copies} {time} {Changed}");

    public void Close() => throw new NotImplementedException();

    public void Enter(string repository) => throw new NotImplementedException();

    public Task RefreshAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<IReadOnlyList<ReferenceCopy>> ForAsync(string workingDirectory, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public void Dispose()
    {
    }
}
