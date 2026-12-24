using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// Tells the developer in Windows when something begins to wait (notice-rules decision): when a notice shows, what it
/// says, when it goes, and what its click opens.
/// </summary>
/// <remarks>
/// It compares what waits (<see cref="WaitingMatters"/>) before and after every hub change. What a repository held when it
/// was first read, or what an earlier run left, is known from the start and never told.
/// </remarks>
/// <param name="post">Brings the timer's callback to the hub's thread; null runs it where the timer does.</param>
public sealed partial class WaitingNotices(
    ForgeHub hub,
    AppWindowViewModel window,
    IWindowsNotices notices,
    IWindowForeground foreground,
    INotificationService messages,
    AppSettings settings,
    Localizer localizer,
    TimeProvider time,
    Action<Action>? post = null) : ObservableObject
{
    private const string SeveralTag = "several";
    private const int NamesShown = 3;

    // Workspaces that begin to wait within this time share one notice.
    private static readonly TimeSpan Together = TimeSpan.FromSeconds(2);

    // An agent that stopped without asking anything often goes on by itself; after this long it does not (quiet-stop-notice).
    private static readonly TimeSpan Quiet = TimeSpan.FromMinutes(1);

    // A click on a repository that is not read yet waits this long for its first read, and for the sessions of the last run.
    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RestoreLimit = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, Watch> _watches = new(RepositoryPaths.Comparer);

    // The agents that stopped without asking anything, and since when, the longest first.
    private readonly List<(Told Stop, long Since)> _stopped = [];

    // What began to wait and is not told yet, what has a notice of its own (by tag), and what the notice of several is about.
    private readonly List<Told> _begun = [];
    private readonly Dictionary<string, Told> _alone = new(StringComparer.Ordinal);
    private readonly List<Told> _several = [];

    private readonly Guid _run = Guid.NewGuid();
    private string? _scope;
    private ITimer? _timer;
    private ITimer? _quietTimer;
    private bool _isFollowing;

    // Completes at the next change of what is watched.
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>暫停通知, until it is unchecked or the app starts again (pause-length decision).</summary>
    [ObservableProperty]
    private bool _isPaused;

    /// <summary>通知只顯示工作區名稱; kept in the settings.</summary>
    [ObservableProperty]
    private bool _namesOnly = settings.LoadNoticeNamesOnly();

    /// <summary>Follows the hub from now on; what waits already gets no notice.</summary>
    public void Start()
    {
        if (_isFollowing)
        {
            return;
        }

        _isFollowing = true;
        _timer = TimerFor(TellBegun);
        _quietTimer = TimerFor(TellQuiet);
        hub.Changed += OnHubChanged;
        window.PropertyChanged += OnWindowChanged;
        window.CloseConfirmed += OnCloseConfirmed;
        notices.Clicked += OnClicked;
        Follow(hub.State, null);
        foreach (var (repository, watch) in _watches)
        {
            watch.IsRead = hub.State.In(repository) is { } state && IsRead(state);
        }
    }

    /// <summary>The app ends: its agents stop, so nothing it told of can be answered any more (notices-on-exit decision).</summary>
    public void Stop()
    {
        if (!_isFollowing)
        {
            return;
        }

        _isFollowing = false;
        hub.Changed -= OnHubChanged;
        window.PropertyChanged -= OnWindowChanged;
        window.CloseConfirmed -= OnCloseConfirmed;
        notices.Clicked -= OnClicked;
        _timer?.Dispose();
        _quietTimer?.Dispose();
        Forget();
        notices.Clear();
    }

    /// <summary>Opens what a clicked notice is about, as its row of 總覽 does, or says that it is handled already.</summary>
    public async Task OpenAsync(string argument)
    {
        window.Show();
        if (NoticeArgument.Parse(argument) is not { } about)
        {
            return;
        }

        if (window.HasUnsavedChanges)
        {
            messages.Show(localizer.Get("notice.unsaved"));
            return;
        }

        DropClicked(about);
        if (!await window.EnsureOpenAsync(about.Group, about.Repository).ConfigureAwait(true))
        {
            return;
        }

        if (about.Matter is not { } matter)
        {
            window.ShowWork();
            return;
        }

        // Also when the app opened it by itself just now, as at its start.
        if (_watches.GetValueOrDefault(about.Repository) is not { IsRead: true })
        {
            // The developer may go elsewhere while the repository is read; then the click is over.
            var page = window.Shell.CurrentViewModel;
            await WaitUntilAsync(() => _watches.GetValueOrDefault(about.Repository) is { IsRead: true }, ReadLimit).ConfigureAwait(true);
            await WaitUntilAsync(() => about.Session is not { } id || hub.State.Sessions.Any(s => s.SessionId == id), RestoreLimit).ConfigureAwait(true);
            if (!ReferenceEquals(page, window.Shell.CurrentViewModel) || !window.IsShellVisible)
            {
                return;
            }
        }

        if (hub.State.In(about.Repository) is not { Loaded: true } state)
        {
            window.ShowWork();
            return;
        }

        var session = about.Session is { } sessionId ? state.Sessions.FirstOrDefault(s => s.SessionId == sessionId) : null;
        var workspace = about.Workspace ?? session?.WorkspaceId;
        var rows = WorkRows.Of(state);
        var row = rows.FirstOrDefault(r => WaitingMatters.Of(r).Any(m => m.Key == matter));
        var isWaiting = row is not null || (workspace is not null && WaitingMatters.Behind(state, workspace).Contains(matter));
        row ??= rows.FirstOrDefault(r => r.WorkspaceId is not null && r.WorkspaceId == workspace);
        var target = row is not null ? WorkRowTexts.Target(about.Repository, row)
            : session is not null ? new ChatTarget(about.Repository, session.SessionId)
            : null;
        if (target is null)
        {
            window.ShowWork();
            messages.Show(localizer.Get("notice.ended"));
            return;
        }

        await window.OpenTargetAsync(target, matter).ConfigureAwait(true);
        if (!isWaiting)
        {
            // Nobody answered a prompt of an app that was killed: its agent ended with it.
            var isInterrupted = about.Run != _run && WaitingMatters.IsPrompt(matter);
            messages.Show(localizer.Get(isInterrupted ? "notice.interrupted" : "notice.handled"));
        }
    }

    partial void OnIsPausedChanged(bool value)
    {
        _begun.Clear();
        _stopped.Clear();
    }

    partial void OnNamesOnlyChanged(bool value)
    {
        try
        {
            settings.SaveNoticeNamesOnly(value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The choice holds for this run.
        }
    }

    private ITimer TimerFor(Action action) =>
        time.CreateTimer(_ => (post ?? (a => a()))(action), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    private static bool IsRead(HubState state) => state.Loaded && state.Workspaces.All(w => w.Path.Length == 0 || state.Details.ContainsKey(w.Id));

    // An input of the app's own agents, not of a read: what it brings begins now, also before the repository was read.
    private static bool IsLive(HubInput? input) =>
        input is PermissionRequested or AgentSessionOpened or AgentSessionEnded or MessageSent or ChatEventReceived;

    private static bool IsListOf(HubInput? input, HubState state, string repository) => input switch
    {
        WorkspacesListed listed => RepositoryPaths.Same(listed.Repository ?? state.RepositoryPath, repository) && RepositoryPaths.Same(state.RepositoryPath, repository),
        RepositoryRead { Loaded: true } read => RepositoryPaths.Same(read.Repository, repository),
        _ => false,
    };

    private static string RowKey(string repository, WorkRow row) => repository.ToUpperInvariant() + "|" + (row.WorkspaceId ?? row.SessionId?.ToString("D"));

    // Windows takes at most 64 characters. The same row has the same tag in the next run, so its notice replaces an old one.
    private static string TagOf(string rowKey) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rowKey)))[..32];

    private void OnHubChanged(object? sender, HubChangedEventArgs e)
    {
        if (!e.IsConversationOnly)
        {
            Follow(e.State, e.Input);
        }
    }

    private void OnWindowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(AppWindowViewModel.IsWorkOpen))
        {
            Follow(hub.State, null);
        }
    }

    private void OnCloseConfirmed(object? sender, EventArgs e) => Stop();

    private void OnClicked(object? sender, string argument) => _ = OpenAsync(argument);

    // The open group, or the open repository without one (open-group-only decision).
    private (string? Scope, IReadOnlyList<string> Repositories) ScopeOf(HubState state)
    {
        if (window.IsWorkOpen && window.Group is { } group)
        {
            return ("group:" + group.Id, group.Folders);
        }

        return window.IsWorkOpen && state.RepositoryPath is { } repository && RepositoryPaths.Same(repository, window.RepositoryPath)
            ? ("repository:" + repository.ToUpperInvariant(), [repository])
            : (null, []);
    }

    private void Follow(HubState state, HubInput? input)
    {
        var (scope, repositories) = ScopeOf(state);
        if (scope != _scope)
        {
            Forget();

            // Before the first one, the notices are those that an app that was killed left: their click still leads here.
            if (_scope is not null)
            {
                notices.Clear();
            }

            _scope = scope;
        }

        foreach (var gone in _watches.Keys.Where(r => !repositories.Contains(r, RepositoryPaths.Comparer)).ToList())
        {
            _watches.Remove(gone);
        }

        foreach (var repository in repositories)
        {
            if (state.In(repository) is { } slice)
            {
                Compare(repository, slice, state, input);
            }
        }

        TakeAwayHandled();
        var changed = _changed;
        _changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        changed.TrySetResult();
    }

    private void Compare(string repository, HubState slice, HubState state, HubInput? input)
    {
        if (!_watches.TryGetValue(repository, out var watch))
        {
            _watches.Add(repository, watch = new Watch());
        }

        var tells = input is not SessionRestored && (watch.IsRead || IsLive(input));
        var waiting = new HashSet<string>(StringComparer.Ordinal);
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in WorkRows.Of(slice))
        {
            var matters = WaitingMatters.Of(row);
            var begun = matters.Select(m => m.Key).Where(k => !watch.Known.Contains(k)).ToList();
            waiting.UnionWith(matters.Select(m => m.Key));
            known.UnionWith(matters.Select(m => m.Key));

            // What waits behind something else is no news when that is handled; what the row hides while nothing waits is.
            foreach (var behind in row.WorkspaceId is { } id ? WaitingMatters.Behind(slice, id) : [])
            {
                waiting.Add(behind);
                if (row.IsWaiting || watch.Known.Contains(behind))
                {
                    known.Add(behind);
                }
            }

            // A stop behind something that waits is no news either, and no wait: its notice goes.
            if (row is { IsWaiting: true, Pause: null } && StopBehind(slice, row) is { } stop)
            {
                known.Add(stop);
            }

            if (!tells || begun.Count == 0 || IsPaused)
            {
                continue;
            }

            if (row.Pause is not null)
            {
                BeginStop(new Told(RowKey(repository, row), repository, [.. begun.Where(k => !watch.ToldStops.Contains(k))]));
            }
            else if (!IsVisible(repository, slice, row))
            {
                Begin(RowKey(repository, row), repository, begun);
            }
        }

        (watch.Known, watch.Waiting) = (known, waiting);
        watch.IsListed |= IsListOf(input, state, repository);
        watch.IsRead |= watch.IsListed && IsRead(slice);
    }

    // The stop that the row would show if nothing waited in it.
    private static string? StopBehind(HubState slice, WorkRow row)
    {
        var session = row.SessionId ?? (row.WorkspaceId is { } id ? WorkspaceSessions.Find(slice, id)?.SessionId : null);
        return session is { } key && slice.Transcripts.GetValueOrDefault(key)?.Pause is { } pause
            ? WaitingMatters.Of(row with { Section = null, Item = null, Others = [], Pause = pause })[0].Key
            : null;
    }

    private void BeginStop(Told stop)
    {
        if (stop.Matters.Count == 0)
        {
            return;
        }

        _stopped.Add((stop, time.GetTimestamp()));
        if (_stopped.Count == 1)
        {
            _quietTimer?.Change(Quiet + Together, Timeout.InfiniteTimeSpan);
        }
    }

    // Tells the agents that stayed stopped for the whole time, once each. It comes a little later than the first one's minute,
    // so that those that stopped together share one notice.
    private void TellQuiet()
    {
        if (_isFollowing && _stopped.Count > 0 && LeftOf(_stopped[0].Since) <= TimeSpan.Zero)
        {
            foreach (var (stop, _) in _stopped.Where(s => time.GetElapsedTime(s.Since) >= Quiet).ToList())
            {
                _watches[stop.Repository].ToldStops.UnionWith(stop.Matters);
                Begin(stop.Row, stop.Repository, [.. stop.Matters]);
            }

            _stopped.RemoveAll(s => time.GetElapsedTime(s.Since) >= Quiet);
            TellBegun();
        }

        if (_isFollowing && _stopped.Count > 0)
        {
            // A timer counts whole milliseconds.
            _quietTimer?.Change(LeftOf(_stopped[0].Since) + TimeSpan.FromMilliseconds(1), Timeout.InfiniteTimeSpan);
        }
    }

    private TimeSpan LeftOf(long since) => Quiet + Together - time.GetElapsedTime(since);

    // A stop is told only while the main window is not in front, whatever its page shows (quiet-stop-notice decision).
    private bool IsSeen(string repository, HubState slice, WorkRow row) =>
        row.Pause is not null ? foreground.IsForeground : IsVisible(repository, slice, row);

    // 看得到: the main window is in front and its page shows the row, or its workspace or chat (notice-rules-detail decision).
    private bool IsVisible(string repository, HubState slice, WorkRow row)
    {
        if (!foreground.IsForeground || !window.IsShellVisible)
        {
            return false;
        }

        var isCurrent = RepositoryPaths.Same(repository, window.RepositoryPath);
        return window.Shell.CurrentViewModel switch
        {
            OverviewViewModel => window.Group is not null,
            WorkspacesViewModel list => !list.Repositories.Any(r => r.IsCollapsed && RepositoryPaths.Same(r.Path, repository)),
            WorkspaceDetailViewModel detail => isCurrent && !detail.IsFinished && row.WorkspaceId is not null && detail.WorkspaceId == row.WorkspaceId,
            ChatsViewModel { Selected.SessionId: { } selected } => isCurrent
                && (row.SessionId == selected
                    || (row.WorkspaceId is not null && slice.Sessions.Any(s => s.SessionId == selected && s.WorkspaceId == row.WorkspaceId))),
            _ => false,
        };
    }

    private void Begin(string row, string repository, List<string> matters)
    {
        if (_begun.Count == 0)
        {
            _timer?.Change(Together, Timeout.InfiniteTimeSpan);
        }

        if (_begun.Find(b => b.Row == row) is { } begun)
        {
            begun.Matters.UnionWith(matters);
        }
        else
        {
            _begun.Add(new Told(row, repository, [.. matters]));
        }
    }

    private void TellBegun()
    {
        var begun = _begun.Where(b => Find(b) is { } found && !IsSeen(b.Repository, found.State, found.Row)).ToList();
        _begun.Clear();
        if (!_isFollowing || begun.Count == 0)
        {
            return;
        }

        if (begun.Count == 1)
        {
            var told = begun[0];
            if (_several.RemoveAll(s => s.Row == told.Row) > 0)
            {
                ShowSeveralAgain();
            }

            ShowAlone(told, isQuiet: false);
            return;
        }

        // The new ones first: at most three names show.
        foreach (var told in begun)
        {
            RemoveAlone(TagOf(told.Row));
        }

        begun.AddRange(_several.Where(s => !begun.Exists(b => b.Row == s.Row)));
        _several.Clear();
        _several.AddRange(begun);
        ShowSeveral(isQuiet: false);
    }

    private void TakeAwayHandled()
    {
        _stopped.RemoveAll(s => IsHandled(s.Stop));
        _begun.RemoveAll(IsHandled);
        foreach (var tag in _alone.Where(p => IsHandled(p.Value)).Select(p => p.Key).ToList())
        {
            RemoveAlone(tag);
        }

        if (_several.RemoveAll(IsHandled) > 0)
        {
            ShowSeveralAgain();
        }
    }

    // Handled anywhere, or the workspace is gone with everything that waited in it.
    private bool IsHandled(Told told)
    {
        if (_watches.GetValueOrDefault(told.Repository) is not { } watch)
        {
            return true;
        }

        told.Matters.IntersectWith(watch.Waiting);
        return told.Matters.Count == 0;
    }

    // Fewer workspaces than before: the notification center follows, nothing pops up.
    private void ShowSeveralAgain()
    {
        if (_several.Count >= 2)
        {
            ShowSeveral(isQuiet: true);
            return;
        }

        notices.Remove(SeveralTag);
        if (_several.Count == 1)
        {
            var last = _several[0];
            _several.Clear();
            ShowAlone(last, isQuiet: true);
        }
    }

    private void ShowSeveral(bool isQuiet)
    {
        var names = string.Join(localizer.Get("ask.headerSep"), _several.Take(NamesShown).Select(NameOf));
        notices.Show(new WindowsNotice(
            SeveralTag,
            localizer.Format(_several.Exists(s => s.Matters.Any(WaitingMatters.IsStop)) ? "notice.severalStopped" : "notice.several", _several.Count),
            _several.Count > NamesShown ? localizer.Format("ask.headersMore", names) : names,
            new NoticeArgument(_several[0].Repository) { Group = window.Group?.Id }.ToString(),
            isQuiet));
    }

    private void ShowAlone(Told told, bool isQuiet)
    {
        if (Find(told) is not var (_, row, matter))
        {
            return;
        }

        var tag = TagOf(told.Row);
        _alone[tag] = told;
        notices.Show(new WindowsNotice(
            tag,
            NameOf(told),
            NamesOnly ? string.Empty : WorkRowTexts.Notice(localizer, row, matter, told.Matters),
            new NoticeArgument(told.Repository)
            {
                Group = window.Group?.Id,
                Workspace = row.WorkspaceId,
                Session = row.SessionId ?? (matter.Item is null ? null : WorkRows.SessionOf(matter.Item)),
                Matter = matter.Key,
                Run = _run,
            }.ToString(),
            isQuiet));
    }

    private void RemoveAlone(string tag)
    {
        if (_alone.Remove(tag))
        {
            notices.Remove(tag);
        }
    }

    // Windows takes a clicked notice away; a later change must not bring it back.
    private void DropClicked(NoticeArgument about)
    {
        if (about.Matter is null)
        {
            _several.Clear();
            notices.Remove(SeveralTag);
        }
        else
        {
            foreach (var tag in _alone.Where(p => RepositoryPaths.Same(p.Value.Repository, about.Repository) && p.Value.Matters.Contains(about.Matter)).Select(p => p.Key).ToList())
            {
                RemoveAlone(tag);
            }
        }
    }

    private void Forget()
    {
        _watches.Clear();
        _stopped.Clear();
        _begun.Clear();
        _alone.Clear();
        _several.Clear();
    }

    // The row that has the most urgent of the matters now: a chat may have become a workspace's meanwhile.
    private (HubState State, WorkRow Row, WaitingMatter Matter)? Find(Told told)
    {
        if (hub.State.In(told.Repository) is not { } state)
        {
            return null;
        }

        foreach (var row in WorkRows.Of(state))
        {
            if (WaitingMatters.Of(row).FirstOrDefault(m => told.Matters.Contains(m.Key)) is { } matter)
            {
                return (state, row, matter);
            }
        }

        return null;
    }

    private string NameOf(Told told) => Find(told) is not var (state, row, _) ? string.Empty
        : row.WorkspaceId is { } id ? state.Workspaces.First(w => w.Id == id).Title is { Length: > 0 } title ? title : id
        : state.Sessions.FirstOrDefault(s => s.SessionId == row.SessionId) is { } session ? ChatsViewModel.TitleOf(state, session)
        : string.Empty;

    private async Task WaitUntilAsync(Func<bool> isTrue, TimeSpan limit)
    {
        var until = time.GetUtcNow() + limit;
        while (!isTrue() && until - time.GetUtcNow() is { Ticks: > 0 } left)
        {
            await Task.WhenAny(_changed.Task, Task.Delay(left, time)).ConfigureAwait(true);
        }
    }

    // What one repository held at the last change: the keys told or known, and those of all that waits.
    private sealed class Watch
    {
        public HashSet<string> Known { get; set; } = [];

        public HashSet<string> Waiting { get; set; } = [];

        /// <summary>The stops whose minute is over: the same one is not told again after the agent was at work in between.</summary>
        public HashSet<string> ToldStops { get; } = [];

        /// <summary>True once a list arrived after the repository was opened.</summary>
        public bool IsListed { get; set; }

        /// <summary>True once everything on that list was read: what waits from then on is new.</summary>
        public bool IsRead { get; set; }
    }

    private sealed record Told(string Row, string Repository, HashSet<string> Matters);
}
