using System.IO;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;

namespace Sforge.App.ViewModels;

/// <summary>
/// One repository of the open group as a build of a page sees it; <see cref="State"/> is null while the hub does not hold
/// it. <see cref="IsUnsettled"/>: listed, but its workspaces are still being read and nothing has shown up that waits.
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
    int WaitingCount,
    bool IsUnsettled)
{
    /// <summary>How many rows have an agent that stopped (paused-state decision).</summary>
    public int PausedCount => Rows.Count(r => r.Pause is not null);

    /// <summary>The repositories in the group's order.</summary>
    public static List<GroupRepository> Of(HubState state, RepositoryGroup group, IFileSystem files)
    {
        var keys = RepositoryNames.Keys(group.Folders);
        return [.. group.Folders.Select((folder, i) =>
        {
            var slice = state.In(folder);
            var rows = slice is null ? [] : WorkRows.Of(slice);
            var waiting = rows.Count(r => r.IsWaiting);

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
                waiting,
                IsUnsettled: slice is { Loaded: true } && !isMissing && isSetUp && waiting == 0 && !slice.Workspaces.All(w => slice.Details.ContainsKey(w.Id)));
        })];
    }

    public static bool IsSetUpIn(string repository, IFileSystem files) => files.FileExists(System.IO.Path.Combine(repository, ".sforge.json"));

    /// <summary>What waits stays also when the repository cannot be read: its agents are the app's own.</summary>
    public bool Shows(WorkRow row) => row.IsWaiting || !IsUnreadable;

    /// <summary>Why it cannot be read.</summary>
    public string UnreadableText(Localizer localizer) =>
        IsMissing ? localizer.Get("overview.missing")
        : !IsSetUp ? localizer.Get("overview.notSetUp")
        : localizer.Format("overview.failed", State?.Error ?? string.Empty);

    /// <summary>"編輯專案組 ›" or "到檢查頁 ›": where one that cannot be read is repaired; null for the others.</summary>
    public string? FixText(Localizer localizer) => !IsUnreadable ? null : localizer.Get(IsMissing ? "overview.toEdit" : "overview.toCheck");

    /// <summary>The oldest read counts: the page is no newer than that. A read that failed after a good one says so.</summary>
    public static string RefreshText(IReadOnlyList<GroupRepository> repositories, Localizer localizer, TimeProvider time)
    {
        var readable = repositories.Where(p => p is { IsUnreadable: false, State: not null }).Select(p => p.State!).ToList();
        return readable.Min(s => s.RefreshedAt) is { } at
            ? localizer.Format(readable.Any(s => s.Error is not null) ? "issues.refreshFailed" : "workspaces.refreshed", WorkspacesViewModel.Ago(localizer, time, at))
            : string.Empty;
    }
}
