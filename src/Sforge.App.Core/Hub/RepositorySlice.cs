namespace Sforge.App.Core.Hub;

/// <summary>
/// What the hub holds of a repository of the open group that is not the current one (group-slices decision): the same
/// parts of <see cref="HubState"/> that belong to one repository.
/// </summary>
public sealed record RepositorySlice(
    IReadOnlyList<WorkspaceInfo> Workspaces,
    bool Loaded,
    DateTimeOffset? RefreshedAt,
    string? Error,
    IReadOnlyDictionary<string, WorkspaceDetail> Details,
    IReadOnlyDictionary<string, ReviewDraft> Drafts,
    IReadOnlyList<string> Merged,
    string? MergeError)
{
    /// <summary>How many workspaces of the repository the app ended (<see cref="HubState.Ends"/>).</summary>
    internal int Ends { get; init; }

    public static RepositorySlice Empty { get; } = new(
        [], false, null, null, new Dictionary<string, WorkspaceDetail>(), new Dictionary<string, ReviewDraft>(), [], null);
}

/// <summary>A group was opened: the hub keeps a slice of each of its repositories.</summary>
public sealed record GroupOpened(IReadOnlyList<string> Repositories, DateTimeOffset At) : HubInput(At);

/// <summary>The group was closed: only the current repository stays.</summary>
public sealed record GroupClosed(DateTimeOffset At) : HubInput(At);

/// <summary>
/// The feed of a repository of the group read it. <see cref="Merged"/> is null while its merges were not checked. A read
/// of the current repository, or of one outside the group, changes nothing: it came too late.
/// </summary>
public sealed record RepositoryRead(
    string Repository,
    IReadOnlyList<WorkspaceInfo> Workspaces,
    bool Loaded,
    DateTimeOffset? RefreshedAt,
    string? Error,
    IReadOnlyDictionary<string, WorkspaceDetail> Details,
    IReadOnlyList<string>? Merged,
    DateTimeOffset At) : HubInput(At)
{
    /// <summary>The <see cref="RepositorySlice.Ends"/> that the feed knew of; null when it does not tell.</summary>
    internal int? Ends { get; init; }
}

/// <summary>The slice of a repository that is not the current one changed.</summary>
public sealed record SliceChanged(string Repository) : HubChange;
