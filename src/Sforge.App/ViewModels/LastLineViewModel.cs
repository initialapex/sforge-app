using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>
/// The last finished sentence of one agent, "lead：…" and 剛剛 or N 分鐘前, for the banner and the rows. The sentence changes
/// at most once in <see cref="Pace"/> and then to the newest one (last-line-rules decision); the time goes on by itself.
/// </summary>
public sealed partial class LastLineViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan Pace = TimeSpan.FromSeconds(2);

    private readonly Func<LastLine?> _read;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly ITimer _timer;

    private LastLine? _shown;
    private long? _changedAt;
    private bool _isBehind;
    private bool _isDisposed;

    /// <param name="read">The newest line of the agent; it is asked for only when the shown one may change.</param>
    public LastLineViewModel(Func<LastLine?> read, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        _read = read;
        _localizer = localizer;
        _time = time;
        _timer = time.CreateTimer(_ => Post(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        Refresh();
    }

    /// <summary>"lead：" and the sentence; null while there is none, and then nothing shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string? _text;

    /// <summary>"· 剛剛 ›" or "· N 分鐘前 ›".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string? _ageText;

    /// <summary>What a screen reader says when the developer goes to the line; its changes are not announced.</summary>
    public string AccessibleName => $"{Text} {AgeText}";

    /// <summary>The agent said something: the line follows now, or when <see cref="Pace"/> is over.</summary>
    public void Refresh()
    {
        _isBehind = true;
        Update();
    }

    public void Dispose()
    {
        _isDisposed = true;
        _timer.Dispose();
    }

    private void Update()
    {
        if (_isDisposed)
        {
            return;
        }

        TimeSpan Left() => _changedAt is { } at ? Pace - _time.GetElapsedTime(at) : TimeSpan.Zero;
        if (_isBehind && Left() <= TimeSpan.Zero)
        {
            _isBehind = false;
            if (_read() is { } line && line != _shown)
            {
                _shown = line;
                _changedAt = _time.GetTimestamp();
                Text = _localizer.Format("lastLine.text", line.Text);
            }
        }

        var due = _isBehind ? Left() : Timeout.InfiniteTimeSpan;
        if (_shown is { } shown)
        {
            AgeText = _localizer.Format("lastLine.age", WorkspacesViewModel.Ago(_localizer, _time, shown.At));
            var second = Math.Max(0, (_time.GetUtcNow() - shown.At).TotalSeconds) % 60;
            var minute = TimeSpan.FromSeconds(60 - second);
            due = _isBehind && due < minute ? due : minute;
        }

        _timer.Change(due, Timeout.InfiniteTimeSpan);
    }

    private void Post()
    {
        if (_context is null)
        {
            Update();
        }
        else
        {
            _context.Post(_ => Update(), null);
        }
    }
}

/// <summary>
/// The last lines that one page shows, one per session: the same object stays while the page derives its rows again, so the
/// pace holds and a sentence changes no row.
/// </summary>
internal sealed class LastLines
{
    private readonly ForgeHub _hub;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly Dictionary<Guid, LastLineViewModel> _shown = [];

    public LastLines(ForgeHub hub, Localizer localizer, TimeProvider time)
    {
        _hub = hub;
        _localizer = localizer;
        _time = time;
        hub.Changed += (_, e) =>
        {
            if (e.Input is ChatEventReceived { Event: TextDelta or AssistantText { ParentToolUseId: null } } said && _shown.TryGetValue(said.Event.SessionId, out var line))
            {
                line.Refresh();
            }
        };
    }

    /// <summary>
    /// The line of the app's agent whose state <paramref name="status"/> is: the workspace's own, or the app's chat that works
    /// there. Null for a terminal's agent, whose conversation the app does not have, and without an agent.
    /// </summary>
    public LastLineViewModel? Of(HubState state, string workspaceId, WorkspaceStatus status)
    {
        var session = status.IsTerminal ? null : status.VisitorId ?? WorkspaceSessions.Find(state, workspaceId)?.SessionId;
        if (session is not { } id)
        {
            return null;
        }

        if (_shown.TryGetValue(id, out var line))
        {
            // The end of a turn finishes the sentence that was being written.
            line.Refresh();
            return line;
        }

        return _shown[id] = new LastLineViewModel(() => _hub.State.Transcripts.GetValueOrDefault(id) is { } said ? LastLine.Of(said) : null, _localizer, _time);
    }

    /// <summary>Lets go of the lines that the page shows no more.</summary>
    public void KeepOnly(IEnumerable<LastLineViewModel?> shown)
    {
        var kept = shown.ToHashSet();
        foreach (var (id, line) in _shown.Where(s => !kept.Contains(s.Value)).ToList())
        {
            line.Dispose();
            _shown.Remove(id);
        }
    }
}
