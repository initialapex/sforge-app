using Sforge.App.Core.Hub;

namespace Sforge.App.ViewModels;

/// <summary>
/// What the developer has not finished on a page, for each repository of the group: a switch puts it away and brings
/// back what the other repository has, as the hub does with the answers of the decision cards. A repository that the
/// hub does not hold any more (another folder was opened) is forgotten.
/// </summary>
internal sealed class KeptByRepository<T>(string? repository)
    where T : class
{
    private readonly Dictionary<string, T> _kept = new(RepositoryPaths.Comparer);
    private string? _repository = repository;

    /// <summary>
    /// True when the snapshot is of another repository than the last one. <paramref name="left"/> is put away then, and
    /// <paramref name="found"/> is what was put away for the new one, or null.
    /// </summary>
    /// <param name="isLeftKept">False when the hub has let go of the repository that was left.</param>
    public bool HasSwitched(HubState state, Func<T> left, out T? found, out bool isLeftKept)
    {
        (found, isLeftKept) = (null, true);
        if (RepositoryPaths.Same(state.RepositoryPath, _repository))
        {
            return false;
        }

        isLeftKept = _repository is not null && state.In(_repository) is not null;
        if (isLeftKept)
        {
            _kept[_repository!] = left();
        }

        _repository = state.RepositoryPath;
        if (_repository is not null && _kept.Remove(_repository, out var there))
        {
            found = there;
        }

        foreach (var gone in _kept.Keys.Where(r => state.In(r) is null).ToList())
        {
            _kept.Remove(gone);
        }

        return true;
    }

    /// <summary>What is put away for a repository that is not shown; null when there is nothing.</summary>
    public T? Of(string? repository) => repository is null ? null : _kept.GetValueOrDefault(repository);

    /// <summary>Changes what is put away for a repository that is not shown; nothing when there is nothing.</summary>
    public void Put(string? repository, T value)
    {
        if (Of(repository) is not null)
        {
            _kept[repository!] = value;
        }
    }
}
