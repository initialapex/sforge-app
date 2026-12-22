using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>已結束: the finished workshops of the repository, or of every repository of the open group, by closing day.</summary>
public partial class WorkspacesViewModel
{
    // The ids of the last live list of each repository: a workspace that leaves one makes the archives stale (archive-reads).
    private readonly Dictionary<string, HashSet<string>> _liveIds = new(RepositoryPaths.Comparer);

    // The last archive of each repository that was read, and why the last read of one failed.
    private readonly Dictionary<string, IReadOnlyList<ArchivedTask>> _archives = new(RepositoryPaths.Comparer);
    private readonly Dictionary<string, string> _archiveErrors = new(RepositoryPaths.Comparer);

    // Whose archives they are: the group, or the one repository.
    private string? _archiveScope;
    private IReadOnlyList<string> _archiveFolders = [];
    private bool _archiveStale;

    // Counts the reads, so that a late answer of an older one is dropped; how many repositories the last one still waits for.
    private int _archiveReads;
    private int _archivesToCome;

    /// <summary>進行中 (WorkspacesFilter-Active).</summary>
    public string ActiveFilterText { get; }

    /// <summary>已結束 (WorkspacesFilter-Finished).</summary>
    public string FinishedFilterText { get; }

    /// <summary>The hint and name of FinishedSearch.</summary>
    public string SearchPlaceholder => _localizer.Get(_openGroup?.Current is null ? "finished.search.placeholder" : "finished.search.placeholderGroup");

    /// <summary>FinishedSearchClear.</summary>
    public string ClearSearchText { get; }

    /// <summary>The tooltip of a row's PR link (FinishedPr-&lt;id&gt;).</summary>
    public string OpenPrToolTip { get; }

    /// <summary>The finished workshops by closing day: today, yesterday, week, then yyyy-MM, newest first (finished-design).</summary>
    public ObservableCollection<FinishedGroupViewModel> FinishedGroups { get; } = [];

    /// <summary>The 已結束 search box (FinishedSearch): filters the rows by title or id (finished-search).</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>True when the search matches no row (FinishedNoMatch).</summary>
    [ObservableProperty]
    private bool _isNoMatch;

    /// <summary>The text of FinishedNoMatch.</summary>
    [ObservableProperty]
    private string _noMatchText = string.Empty;

    /// <summary>FinishedSearchClear, and Esc in the search box.</summary>
    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    /// <summary>開啟 of a finished row (FinishedOpen-&lt;id&gt;): the read-only detail.</summary>
    [RelayCommand]
    private void OpenFinished(FinishedRowViewModel row)
    {
        if (row.Repository is { } repository)
        {
            OpenRequested?.Invoke(this, new FinishedTarget(repository, row.Id));
        }
        else
        {
            _opener?.OpenFinished(row.Id);
        }
    }

    /// <summary>The PR link of a finished row (FinishedPr-&lt;id&gt;), in the browser.</summary>
    [RelayCommand]
    private void OpenPr(FinishedRowViewModel row)
    {
        if (row.PrUrl is { } url)
        {
            _links?.Open(url);
        }
    }

    // The first showing of 已結束, and the next one after the archive went stale, read it (archive-reads).
    partial void OnShowFinishedChanged(bool value)
    {
        if (value && (_archiveStale || (_archives.Count == 0 && _archivesToCome == 0)))
        {
            _ = ReadArchivesAsync();
        }

        ShowView();
    }

    partial void OnSearchTextChanged(string value)
    {
        BuildFinished();
        ShowView();
    }

    // Never throws: a failed or too old CLI shows as ErrorText under 已結束. The awaits stay on the UI thread. Each
    // repository shows as soon as it answers, so a slow one holds nobody up.
    private Task ReadArchivesAsync()
    {
        _archiveStale = false;
        var read = ++_archiveReads;
        if (_archive is null)
        {
            foreach (var folder in _archiveFolders)
            {
                _archives[folder] = [];
            }

            BuildFinished();
            ShowView();
            return Task.CompletedTask;
        }

        var isGroup = _openGroup?.Current is not null;
        var folders = _archiveFolders;
        _archivesToCome = folders.Count;
        ShowView();
        return Task.WhenAll(folders.Select(folder => ReadArchiveAsync(_archive, folder, isGroup, read)));
    }

    private async Task ReadArchiveAsync(IArchiveReader archive, string folder, bool isGroup, int read)
    {
        var isMissing = isGroup && !_files!.DirectoryExists(folder);
        var result = isMissing ? CliResult<IReadOnlyList<ArchivedTask>>.Failed(_localizer.Get("finished.folderMissing"))
            : isGroup ? await archive.ListAsync(folder)
            : await archive.ListAsync();
        if (read != _archiveReads)
        {
            // A newer read runs, or another group is open; its answer is the one to show.
            return;
        }

        _archivesToCome--;
        if (result.Status == CliStatus.Ok)
        {
            _archives[folder] = result.Value!;
            _archiveErrors.Remove(folder);
        }
        else
        {
            _archiveErrors[folder] = result.Status == CliStatus.TooOld ? _localizer.Get("finished.tooOld")
                : isGroup ? result.Message ?? string.Empty
                : _localizer.Format("finished.error", result.Message);
        }

        BuildFinished();
        ShowView();
    }

    // One line per repository that could not be read, by its name.
    private string? FinishedErrorText()
    {
        var names = FinishedNames();
        var errors = _archiveFolders
            .Where(_archiveErrors.ContainsKey)
            .Select(f => names is null ? _archiveErrors[f] : _localizer.Format("finished.errorOf", names[f], _archiveErrors[f]))
            .ToList();
        return errors.Count == 0 ? null : string.Join(Environment.NewLine, errors);
    }

    // The names of the group's repositories; null without a group.
    private Dictionary<string, string>? FinishedNames() =>
        _openGroup?.Current is null
            ? null
            : _archiveFolders.Zip(RepositoryNames.Keys(_archiveFolders)).ToDictionary(x => x.First, x => x.Second, RepositoryPaths.Comparer);

    // Another repository or group starts on 進行中 and forgets the archives (a read still running is dropped); a switch
    // inside a group keeps them. A workspace that left a live list, or a group with other repositories, makes them stale.
    private void TrackArchive(HubState state)
    {
        var group = _openGroup?.Current;
        var scope = group is null ? state.RepositoryPath : "group:" + group.Id;
        IReadOnlyList<string> folders = group?.Folders ?? [state.RepositoryPath ?? string.Empty];
        if (!RepositoryPaths.Same(scope, _archiveScope))
        {
            _archiveScope = scope;
            _archiveFolders = folders;
            ForgetArchives();
            OnPropertyChanged(nameof(SearchPlaceholder));
            SearchText = string.Empty;
            ShowFinished = false;
            BuildFinished();
        }
        else if (!folders.SequenceEqual(_archiveFolders, RepositoryPaths.Comparer))
        {
            _archiveFolders = folders;
            ForgetArchives();
            BuildFinished();
            if (ShowFinished)
            {
                _ = ReadArchivesAsync();
            }
        }

        foreach (var folder in folders)
        {
            if ((group is null ? state : state.In(folder)) is not { Loaded: true } slice)
            {
                continue;
            }

            var ids = slice.Workspaces.Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
            _archiveStale |= _liveIds.TryGetValue(folder, out var before) && !before.IsSubsetOf(ids);
            _liveIds[folder] = ids;
        }
    }

    private void ForgetArchives()
    {
        _archiveReads++;
        _archivesToCome = 0;
        _archiveStale = false;
        _archives.Clear();
        _archiveErrors.Clear();
        _liveIds.Clear();
    }

    // The archived rows the search leaves, newest closed first, by closing day (finished-design, finished-search).
    private void BuildFinished()
    {
        var search = SearchText.Trim();
        var names = FinishedNames();
        var all = _archiveFolders
            .SelectMany(folder => (_archives.GetValueOrDefault(folder) ?? []).Select(t => (Folder: folder, Name: names?.GetValueOrDefault(folder), Task: t)))
            .ToList();
        var rows = all
            .Where(r => search.Length == 0
                || r.Task.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                || r.Task.Id.Contains(search, StringComparison.OrdinalIgnoreCase)
                || r.Name?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)
            .OrderByDescending(r => ClosedAt(r.Task))
            .ToList();

        var today = Local(_time, _time.GetUtcNow()).Date;
        FinishedGroups.Clear();
        foreach (var group in rows.GroupBy(r => DayGroup(today, Local(_time, ClosedAt(r.Task)).DateTime)))
        {
            FinishedGroups.Add(new FinishedGroupViewModel(group.Key.Key, group.Key.Title, group.Count(), [.. group.Select(r => FinishedRow(r.Folder, r.Name, r.Task, today))]));
        }

        IsNoMatch = search.Length > 0 && rows.Count == 0 && all.Count > 0;
        NoMatchText = _localizer.Format(names is null ? "finished.noMatch" : "finished.noMatchGroup", search);
    }

    private static DateTimeOffset ClosedAt(ArchivedTask task) => task.Closed ?? task.Started ?? DateTimeOffset.MinValue;

    // 今天, 昨天, 本週稍早 (from Monday of this week), then the month.
    private (string Key, string Title) DayGroup(DateTime today, DateTime at)
    {
        var days = (today - at.Date).Days;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        return days <= 0 ? ("today", _localizer.Get("finished.group.today"))
            : days == 1 ? ("yesterday", _localizer.Get("finished.group.yesterday"))
            : at.Date >= monday ? ("week", _localizer.Get("finished.group.week"))
            : (at.ToString("yyyy-MM", CultureInfo.InvariantCulture), _localizer.Format("finished.group.month", at));
    }

    private FinishedRowViewModel FinishedRow(string folder, string? repository, ArchivedTask task, DateTime today)
    {
        var closed = Local(_time, ClosedAt(task));
        return new FinishedRowViewModel(
            task.Id,
            task.Title,
            task.Type,
            task.Status,
            ResultText(_localizer, task.Status),
            IsAbandoned(task.Status) && !string.IsNullOrWhiteSpace(task.Reason) ? _localizer.Format("finished.reason", task.Reason) : null,
            PrNumber(task.Pr),
            string.IsNullOrWhiteSpace(task.Pr) ? null : task.Pr,
            closed.Date == today ? closed.ToString("HH:mm", CultureInfo.InvariantCulture) : ClosedDay(_localizer, _time, closed),
            Span(_localizer, task.Started, task.Closed) is { } span ? _localizer.Format("finished.duration", span) : null)
        {
            Key = repository is null ? task.Id : $"{repository}-{task.Id}",
            RepositoryText = repository,
            Repository = repository is null ? null : folder,
        };
    }

    /// <summary>已合併, 已發佈 or 已放棄; any other status as the CLI wrote it.</summary>
    internal static string ResultText(Localizer localizer, string status) => status switch
    {
        "merged" or "released" or "abandoned" => localizer.Get("finished.result." + status),
        _ => status,
    };

    internal static bool IsAbandoned(string status) => string.Equals(status, "abandoned", StringComparison.Ordinal);

    /// <summary>"#n" of a PR link that ends in its number; "PR" for another link; null without one.</summary>
    internal static string? PrNumber(string? url) =>
        string.IsNullOrWhiteSpace(url) ? null
        : Regex.Match(url, @"(\d+)/?$") is { Success: true } match ? "#" + match.Groups[1].Value
        : "PR";

    /// <summary>"MM/dd（週）HH:mm" in the local time zone.</summary>
    internal static string ClosedDay(Localizer localizer, TimeProvider time, DateTimeOffset at)
    {
        var local = Local(time, at);
        var weekday = localizer.Get("finished.weekdays").Split(',')[(int)local.DayOfWeek];
        return localizer.Format(
            "finished.closedDay",
            local.ToString("MM/dd", CultureInfo.InvariantCulture),
            weekday,
            local.ToString("HH:mm", CultureInfo.InvariantCulture));
    }

    /// <summary>"5 分", "5 小時 23 分", "1 天 23 小時" from start to end; null when either is missing.</summary>
    internal static string? Span(Localizer localizer, DateTimeOffset? start, DateTimeOffset? end)
    {
        if (start is not { } from || end is not { } to)
        {
            return null;
        }

        var minutes = Math.Max(0, (int)(to - from).TotalMinutes);
        return minutes < 60 ? localizer.Format("finished.span.minutes", minutes)
            : minutes < 24 * 60 ? localizer.Format("finished.span.hours", minutes / 60, minutes % 60)
            : localizer.Format("finished.span.days", minutes / (24 * 60), minutes / 60 % 24);
    }

    internal static DateTimeOffset Local(TimeProvider time, DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, time.LocalTimeZone);
}
