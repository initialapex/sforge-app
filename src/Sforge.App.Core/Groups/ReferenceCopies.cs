using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Groups;

/// <summary>
/// The app's own copy of a repository for agents to read (reference-copy decision): <see cref="Path"/> is checked out
/// at <see cref="Commit"/> of <see cref="Ref"/>; <see cref="Source"/> is the developer's checkout, which stays untouched.
/// </summary>
public sealed record ReferenceCopy(string Name, string Source, string Path, string Ref, string Commit);

/// <summary>Makes and refreshes the copies.</summary>
public interface IReferenceCopies
{
    /// <summary>
    /// The copy of <paramref name="source"/> at the newest base branch; null when there is none and none could be made.
    /// A refresh that fails gives the copy as it is.
    /// </summary>
    Task<ReferenceCopy?> PrepareAsync(string source, CancellationToken cancellationToken = default);

    /// <summary>Deletes the copies of repositories that are not in <paramref name="sources"/>.</summary>
    void Prune(IEnumerable<string> sources);
}

/// <summary>Keeps the copies in <c>&lt;data-dir&gt;\references\&lt;name&gt;-&lt;hash&gt;</c>.</summary>
public sealed class ReferenceCopies(string dataRoot, IProcessRunner runner, TimeProvider time) : IReferenceCopies
{
    /// <summary>The remote name under which a copy holds the developer's local branches.</summary>
    public const string CheckoutRemote = "checkout";

    /// <summary>How long a fetched base branch counts as the newest.</summary>
    public static readonly TimeSpan Freshness = TimeSpan.FromMinutes(2);

    public string Folder => Path.Combine(dataRoot, "references");

    public Task<ReferenceCopy?> PrepareAsync(string source, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException($"{runner} {time}");

    public void Prune(IEnumerable<string> sources) => throw new NotImplementedException();
}
