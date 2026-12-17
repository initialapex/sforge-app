using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>One segment of the six-segment phase bar.</summary>
public enum PhaseSegment
{
    Todo,
    Done,
    Current,
}

/// <summary>
/// The workspace list (screen B, APP-15): the hub's workspaces grouped 等你 / 執行中 / 閒置 by their
/// <see cref="WorkspaceStatus"/>, with the refresh status and button in the page header. A singleton that subscribes to
/// the hub once (threading-and-lifetime decision).
/// </summary>
public partial class WorkspacesViewModel : ObservableObject
{
    /// <summary>The phases of the bar, in order; any other phase shows its name and no filled segment.</summary>
    internal static readonly string[] Phases =["spec", "target", "implement", "verify", "integrate", "pr"];

    /// <summary>The groups in the order the page shows them.</summary>
    private static readonly string[] GroupOrder = ["waiting", "running", "idle"];

    private readonly IWorkspaceSource _source;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    private readonly IWorkspaceOpener? _opener;
    private readonly IChatPanel? _chat;

    public WorkspacesViewModel(ForgeHub hub, IWorkspaceSource source, Localizer localizer, TimeProvider time)
        : this(hub, source, localizer, time, null)
    {
    }

    /// <summary>
    /// The app's constructor: <paramref name="opener"/> shows a workspace's detail page (screen D), <paramref name="chat"/>
    /// its agent's conversation.
    /// </summary>
    public WorkspacesViewModel(ForgeHub hub, IWorkspaceSource source, Localizer localizer, TimeProvider time, IWorkspaceOpener? opener, IChatPanel? chat = null)
        : this(hub, source, localizer, time, opener, chat, null, null)
    {
    }

    /// <summary>
    /// The container's constructor: <paramref name="archive"/> reads the finished workshops of 已結束 (archive-reads),
    /// <paramref name="links"/> opens a finished row's PR.
    /// </summary>
    public WorkspacesViewModel(
        ForgeHub hub,
        IWorkspaceSource source,
        Localizer localizer,
        TimeProvider time,
        IWorkspaceOpener? opener,
        IChatPanel? chat,
        IArchiveReader? archive,
        ILinkOpener? links)
    {
        _opener = opener;
        _chat = chat;
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        _source = source;
        _localizer = localizer;
        _time = time;
        Title = localizer.Get("nav.workspaces");
        Lead = localizer.Get("workspaces.lead");
        RefreshLabel = localizer.Get("workspaces.refresh");
        LoadingText = localizer.Get("workspaces.loading");
        EmptyText = localizer.Get("workspaces.empty");
        OpenLabel = localizer.Get("workspaces.open");
        ChatLabel = localizer.Get("workspaces.chat");

        // Relative times are recomputed on every hub change, so they are at most one safety refresh (60 s) old.
        // Of a conversation the rows show only whether the agent works: its other inputs (many a second) do not rebuild them.
        hub.Changed += (_, e) =>
        {
            if (!e.IsConversationOnly)
            {
                Build(e.State);
            }
        };
        Build(hub.State);
    }

    public string Title { get; }

    public string Lead { get; }

    public string RefreshLabel { get; }

    public string LoadingText { get; }

    public string EmptyText { get; }

    /// <summary>The groups that have workspaces, in the order 等你, 執行中, 閒置.</summary>
    public ObservableCollection<WorkspaceGroupViewModel> Groups { get; } = [];

    /// <summary>The number of workspaces, shown next to the title.</summary>
    [ObservableProperty]
    private int _count;

    /// <summary>"剛剛更新", "3 分鐘前更新", or "正在更新…"; empty before the first list.</summary>
    [ObservableProperty]
    private string _refreshText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isEmpty;

    /// <summary>"無法讀取工作區：…" after a failed list; null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    [RelayCommand]
    private Task RefreshAsync() => _source.RefreshAsync();

    /// <summary>The 開啟 button of a row (entry-and-back decision).</summary>
    public string OpenLabel { get; }

    /// <summary>The 對話 button of a row (entry-points decision).</summary>
    public string ChatLabel { get; }

    [RelayCommand]
    private void Chat(WorkspaceRowViewModel row) => _chat?.Show(row.Id);

    [RelayCommand]
    private void Open(WorkspaceRowViewModel row) => _opener?.Open(row.Id);

    /// <summary>進行中 (WorkspacesFilter-Active).</summary>
    public string ActiveFilterText { get; } = string.Empty;

    /// <summary>已結束 (WorkspacesFilter-Finished).</summary>
    public string FinishedFilterText { get; } = string.Empty;

    /// <summary>True while 已結束 is selected; false (進行中) at the start (finished-design).</summary>
    [ObservableProperty]
    private bool _showFinished;

    /// <summary>The finished workshops by closing day: today, yesterday, week, then yyyy-MM, newest first (finished-design).</summary>
    public ObservableCollection<FinishedGroupViewModel> FinishedGroups { get; } = [];

    /// <summary>The 已結束 search box (FinishedSearch): filters the rows by title or id (finished-search).</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>True when the search matches no row (FinishedNoMatch).</summary>
    [ObservableProperty]
    private bool _isNoMatch;

    /// <summary>The text of FinishedNoMatch.</summary>
    public string NoMatchText { get; } = string.Empty;

    /// <summary>FinishedSearchClear, and Esc in the search box.</summary>
    [RelayCommand]
    private void ClearSearch() => throw new NotImplementedException();

    /// <summary>開啟 of a finished row (FinishedOpen-&lt;id&gt;): the read-only detail.</summary>
    [RelayCommand]
    private void OpenFinished(FinishedRowViewModel row) => throw new NotImplementedException();

    /// <summary>The PR link of a finished row (FinishedPr-&lt;id&gt;), in the browser.</summary>
    [RelayCommand]
    private void OpenPr(FinishedRowViewModel row) => throw new NotImplementedException();

    /// <summary>The bar's six segments: done before the phase, current at it, todo after; a phase outside the six fills none.</summary>
    internal static IReadOnlyList<PhaseSegment> Segments(string phase)
    {
        var at = Array.IndexOf(Phases, phase);
        return [.. Phases.Select((_, k) => at < 0 || k > at ? PhaseSegment.Todo : k < at ? PhaseSegment.Done : PhaseSegment.Current)];
    }

    /// <summary>The key of a <see cref="WorkspaceStatus"/> in the list and on the detail page: waiting, running, idle, or failed.</summary>
    internal static string StateKey(SessionActivity activity) => activity switch
    {
        SessionActivity.Waiting => "waiting",
        SessionActivity.Working => "running",
        SessionActivity.Failed => "failed",
        _ => "idle",
    };

    /// <summary>剛剛 under a minute, then whole minutes, hours (under a day), and days.</summary>
    internal static string Ago(Localizer localizer, TimeProvider time, DateTimeOffset at)
    {
        var age = time.GetUtcNow() - at;
        return age < TimeSpan.FromMinutes(1) ? localizer.Get("time.justNow")
            : age < TimeSpan.FromHours(1) ? localizer.Format("time.minutes", (int)age.TotalMinutes)
            : age < TimeSpan.FromDays(1) ? localizer.Format("time.hours", (int)age.TotalHours)
            : localizer.Format("time.days", (int)age.TotalDays);
    }

    private void Build(HubState state)
    {
        Count = state.Workspaces.Count;
        IsLoading = state.RepositoryPath is not null && !state.Loaded;
        IsEmpty = state.Loaded && state.Workspaces.Count == 0;
        ErrorText = state.Error is { } error ? _localizer.Format("workspaces.error", error) : null;
        RefreshText = state.Refreshing ? _localizer.Get("workspaces.refreshing")
            : state.RefreshedAt is { } at ? _localizer.Format("workspaces.refreshed", Ago(at))
            : string.Empty;

        // The badges come from the same rule as the inbox, so the rows and the inbox agree.
        var counts = InboxBuilder.Build(state).ByWorkspace;
        var all = state.Workspaces.Select(w => Row(w, WorkspaceStatus.Of(state, w), counts.GetValueOrDefault(w.Id))).ToArray();

        Groups.Clear();
        foreach (var key in GroupOrder)
        {
            // A workspace whose agent failed waits for the developer too: first in 等你.
            var own = all.Where(r => r.StateKey == key);
            var rows = key == "waiting" ? [.. all.Where(r => r.IsFailed), .. own] : own.ToArray();
            if (rows.Length > 0)
            {
                Groups.Add(new WorkspaceGroupViewModel(key, _localizer.Get("workspaces.state." + key), rows.Length, rows));
            }
        }
    }

    private WorkspaceRowViewModel Row(WorkspaceInfo workspace, WorkspaceStatus status, WorkspaceInboxCounts? counts)
    {
        var at = Array.IndexOf(Phases, workspace.Phase);
        var key = StateKey(status.Activity);
        return new WorkspaceRowViewModel(
            workspace.Id,
            workspace.Title,
            workspace.Type,
            ShowTerminal: status.IsTerminal,
            _localizer.Get("workspaces.terminal"),
            at < 0 ? workspace.Phase : $"{workspace.Phase} · {at + 1}/{Phases.Length}",
            Segments(workspace.Phase),
            key,
            _localizer.Get("workspaces.state." + key),
            status.At is { } active ? _localizer.Format("workspaces.updated", Ago(active)) : null)
        {
            Badges = counts is null ? [] : Badges(workspace.Id, counts),
            IsFailed = status.Activity == SessionActivity.Failed,
        };
    }

    // 待決定, 權限確認 (warning red when one is risky), 要驗收, 已合併, in that order; none for a count of 0.
    private List<WorkspaceBadgeViewModel> Badges(string id, WorkspaceInboxCounts counts)
    {
        var badges = new List<WorkspaceBadgeViewModel>();
        if (counts.Decisions > 0)
        {
            badges.Add(new(id, "decide", _localizer.Format("workspaces.badge.decide", counts.Decisions), BadgeTone.Attention));
        }

        if (counts.Permissions > 0)
        {
            badges.Add(new(id, "permission", _localizer.Format("workspaces.badge.permission", counts.Permissions),
                counts.AnyRiskyPermission ? BadgeTone.Warning : BadgeTone.Attention));
        }

        if (counts.ManualCases > 0)
        {
            badges.Add(new(id, "verify", _localizer.Format("workspaces.badge.verify", counts.ManualCases), BadgeTone.Attention));
        }

        if (counts.Merged)
        {
            badges.Add(new(id, "merged", _localizer.Get("workspaces.badge.merged"), BadgeTone.Success));
        }

        return badges;
    }

    private string Ago(DateTimeOffset at) => Ago(_localizer, _time, at);
}

/// <summary>A state group of the list: its key (waiting, running, idle), title, count, and rows.</summary>
public sealed record WorkspaceGroupViewModel(string Key, string Title, int Count, IReadOnlyList<WorkspaceRowViewModel> Rows)
{
    public string AutomationId => $"WorkspaceGroup-{Key}";

    // UI Automation names the list item after it.
    public override string ToString() => Title;
}

/// <summary>
/// One row of the list. <see cref="TimeText"/> is "最後更新 …" with the last activity of the agent whose state the row
/// shows, null when none ever ran; <see cref="ShowTerminal"/> marks a row whose agent is a terminal's.
/// </summary>
public sealed record WorkspaceRowViewModel(
    string Id,
    string Title,
    string Type,
    bool ShowTerminal,
    string TerminalText,
    string PhaseText,
    IReadOnlyList<PhaseSegment> Segments,
    string StateKey,
    string StateText,
    string? TimeText)
{
    /// <summary>The inbox counts of the workspace (待決定, 權限確認, 要驗收, 已合併), in that order; empty when it has none.</summary>
    public IReadOnlyList<WorkspaceBadgeViewModel> Badges { get; init; } = [];

    /// <summary>True when the workspace's app session ended on its own: state 已停止（錯誤）, red dot and border, first in 等你.</summary>
    public bool IsFailed { get; init; }

    // UI Automation names the list item after it.
    public override string ToString() => Title;
}

/// <summary>A closing-day group of 已結束: key today, yesterday, week, or yyyy-MM; its title, count and rows.</summary>
public sealed record FinishedGroupViewModel(string Key, string Title, int Count, IReadOnlyList<FinishedRowViewModel> Rows)
{
    public string AutomationId => $"WorkspaceGroup-{Key}";

    // UI Automation names the list item after it.
    public override string ToString() => Title;
}

/// <summary>
/// One finished workshop of 已結束. <see cref="ResultKey"/> is merged, released or abandoned; <see cref="ReasonText"/>
/// "原因：…" only for an abandoned one with a reason; <see cref="PrText"/> "#n" and <see cref="PrUrl"/> only with a PR;
/// <see cref="ClosedText"/> HH:mm today, else MM/dd（週）HH:mm; <see cref="DurationText"/> "歷時 …" (closed - started).
/// </summary>
public sealed record FinishedRowViewModel(
    string Id,
    string Title,
    string Type,
    string ResultKey,
    string ResultText,
    string? ReasonText,
    string? PrText,
    string? PrUrl,
    string ClosedText,
    string? DurationText)
{
    // UI Automation names the list item after it.
    public override string ToString() => Title;
}

/// <summary>How a badge stands out: attention (the accent), warning red, or success green.</summary>
public enum BadgeTone
{
    Attention,
    Warning,
    Success,
}

/// <summary>One badge of a workspace row; <see cref="Kind"/> is decide, permission, verify, or merged.</summary>
public sealed record WorkspaceBadgeViewModel(string WorkspaceId, string Kind, string Text, BadgeTone Tone)
{
    public string AutomationId => $"WorkspaceBadge-{Kind}-{WorkspaceId}";
}
