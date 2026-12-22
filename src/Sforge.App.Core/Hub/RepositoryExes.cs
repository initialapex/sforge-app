using System.Collections.Concurrent;

namespace Sforge.App.Core.Hub;

/// <summary>
/// The sforge.exe that the environment check of each opened repository used. An action names the repository it was
/// started in and gets that one's exe, also after the developer switched to another repository.
/// </summary>
internal sealed class RepositoryExes
{
    private readonly ConcurrentDictionary<string, string> _exes = new(RepositoryPaths.Comparer);
    private volatile string? _current;

    /// <summary>The app opened the repository with this exe.</summary>
    public void Use(string repository, string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(repository);
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        _exes[repository] = exePath;
        _current = repository;
    }

    /// <summary>The repository (null: the one opened last) with its exe; null when the app did not open it.</summary>
    public (string Repository, string ExePath)? Of(string? repository) =>
        (repository ?? _current) is { } named && _exes.TryGetValue(named, out var exe) ? (named, exe) : null;

    /// <summary>
    /// The same, but one of the group that the app only followed gets the exe of the repository opened last; null when
    /// none was opened.
    /// </summary>
    public (string Repository, string ExePath)? OfOrLast(string? repository) =>
        Of(repository) ?? (repository is not null && Of(null) is { } last ? (repository, last.ExePath) : null);
}
