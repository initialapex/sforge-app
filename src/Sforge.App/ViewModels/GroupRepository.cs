using System.IO;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;

namespace Sforge.App.ViewModels;

/// <summary>
/// One repository of the open group as a build of a page sees it; <see cref="State"/> is null while the hub does not hold
/// it.
/// </summary>
internal sealed record GroupRepository(
    string Key,
    string Path,
    int Place,
    HubState? State,
    bool IsCurrent,
    bool IsReading,
    bool IsUnreadable,
    bool IsMissing,
    bool IsSetUp,
    IReadOnlyList<WorkRow> Rows,
    int WaitingCount)
{
    /// <summary>The repositories in the group's order.</summary>
    public static List<GroupRepository> Of(HubState state, RepositoryGroup group, IFileSystem files)
    {
        var keys = RepositoryNames.Keys(group.Folders);
        return [.. group.Folders.Select((folder, i) =>
        {
            var slice = state.In(folder);
            var rows = slice is null ? [] : WorkRows.Of(slice);

            // A list that fails later keeps the rows it had; only what makes every later read fail too takes them away.
            var isMissing = slice?.Error is not null && !files.DirectoryExists(folder);

            // Without sforge, sforge list does not fail: it is empty, which would read as "nothing to do".
            var isSetUp = IsSetUpIn(folder, files);
            return new GroupRepository(
                keys[i],
                folder,
                i,
                slice,
                IsCurrent: RepositoryPaths.Same(folder, state.RepositoryPath),
                IsReading: slice is null or { Loaded: false, Error: null },
                IsUnreadable: isMissing || slice is { Loaded: true } && !isSetUp || slice is { Loaded: false, Error: not null },
                isMissing,
                isSetUp,
                rows,
                WorkRows.CountWaiting(rows));
        })];
    }

    public static bool IsSetUpIn(string repository, IFileSystem files) => files.FileExists(System.IO.Path.Combine(repository, ".sforge.json"));

    /// <summary>What waits stays also when the repository cannot be read: its agents are the app's own.</summary>
    public bool Shows(WorkRow row) => row.IsWaiting || !IsUnreadable;

    /// <summary>Why it cannot be read.</summary>
    public string UnreadableText(Localizer localizer) =>
        IsMissing ? localizer.Get("repo.missing")
        : !IsSetUp ? localizer.Get("repo.notSetUp")
        : localizer.Format("repo.failed", State?.Error ?? string.Empty);

    /// <summary>"編輯專案組 ›" or "到檢查頁 ›": where one that cannot be read is repaired; null for the others.</summary>
    public string? FixText(Localizer localizer) => !IsUnreadable ? null : localizer.Get(IsMissing ? "repo.toEdit" : "repo.toCheck");

    /// <summary>The oldest read counts: the page is no newer than that. A read that failed after a good one says so.</summary>
    public static string RefreshText(IReadOnlyList<GroupRepository> repositories, Localizer localizer, TimeProvider time)
    {
        var readable = repositories.Where(p => p is { IsUnreadable: false, State: not null }).Select(p => p.State!).ToList();
        return readable.Min(s => s.RefreshedAt) is { } at
            ? localizer.Format(readable.Any(s => s.Error is not null) ? "workspaces.refreshFailed" : "workspaces.refreshed", WorkspacesViewModel.Ago(localizer, time, at))
            : string.Empty;
    }
}
