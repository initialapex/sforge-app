using System.IO;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The manual checks of every workspace the developer looked at in this run: the pinned versions, the drafts of 你看到什麼
/// and the pending verdicts live here, not on a page (reusable-card, return-version decisions). It belongs to the thread
/// that creates it, the one the hub applies its inputs on.
/// </summary>
public sealed class ManualCheckDesk
{
    /// <summary>How long 復原 is offered (pass-undo decision).</summary>
    public static readonly TimeSpan UndoTime = TimeSpan.FromSeconds(5);

    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly List<ManualChecksViewModel> _checks = [];

    public ManualCheckDesk(
        ForgeHub hub,
        IWorkspaceDetailSource details,
        ICheckRecorder recorder,
        ICheckHandoffStore handoffs,
        ICheckEvidence evidence,
        IConversations conversations,
        IFileOpener files,
        IFolderOpener folders,
        IClipboardService clipboard,
        Localizer localizer,
        TimeProvider time,
        IProgramLauncher? programs = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        Hub = hub;
        Details = details;
        Recorder = recorder;
        Handoffs = handoffs;
        Evidence = evidence;
        Conversations = conversations;
        Files = files;
        Folders = folders;
        Clipboard = clipboard;
        Localizer = localizer;
        Time = time;
        Programs = programs;
        Texts = new ManualCheckTexts(localizer);
        hub.Changed += (_, e) =>
        {
            if (!e.IsConversationOnly)
            {
                foreach (var checks in _checks.ToArray())
                {
                    checks.Update();
                }
            }
        };
    }

    internal ForgeHub Hub { get; }

    internal IWorkspaceDetailSource Details { get; }

    internal ICheckRecorder Recorder { get; }

    internal ICheckHandoffStore Handoffs { get; }

    internal ICheckEvidence Evidence { get; }

    internal IConversations Conversations { get; }

    internal IFileOpener Files { get; }

    internal IFolderOpener Folders { get; }

    internal IClipboardService Clipboard { get; }

    internal Localizer Localizer { get; }

    internal TimeProvider Time { get; }

    /// <summary>Opens the programs to check; null where nothing opens one.</summary>
    internal IProgramLauncher? Programs { get; }

    internal ManualCheckTexts Texts { get; }

    /// <summary>True once the app ends: its agents end too, so a handoff is only stored for the next run.</summary>
    internal bool IsEnding { get; private set; }

    /// <summary>The checks of a workspace of <paramref name="repository"/> (null: the current one); the same instance every time.</summary>
    public ManualChecksViewModel For(string? repository, string workspaceId)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        repository ??= Hub.State.RepositoryPath;
        var checks = Find(repository, workspaceId);
        if (checks is null)
        {
            checks = new ManualChecksViewModel(this, new RepositoryHome(Hub, repository), workspaceId);
            _checks.Add(checks);
        }

        return checks;
    }

    /// <summary>The same when somebody looked at them in this run; null otherwise.</summary>
    internal ManualChecksViewModel? Find(string? repository, string workspaceId) =>
        _checks.FirstOrDefault(c => c.WorkspaceId == workspaceId && RepositoryPaths.Same(c.Repository, repository));

    /// <summary>
    /// The window went to the tray, or the app ends when <paramref name="isEnd"/>: every pending verdict is written;
    /// completes when all are.
    /// </summary>
    public Task LeaveAllAsync(bool isEnd = false)
    {
        IsEnding |= isEnd;
        return Task.WhenAll(_checks.Select(c => c.WritePendingAsync()));
    }

    /// <summary>Runs what a timer's thread asks for on the desk's thread.</summary>
    internal void OnContext(Action action)
    {
        if (_context is null || SynchronizationContext.Current == _context)
        {
            action();
        }
        else
        {
            _context.Post(_ => action(), null);
        }
    }

    /// <summary>False when the disk refused the file.</summary>
    internal bool TryStore(string worktree, CheckHandoff handoff)
    {
        try
        {
            Handoffs.Write(worktree, handoff);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

/// <summary>The fixed texts of the cards and of the line below them.</summary>
public sealed class ManualCheckTexts(Localizer localizer)
{
    public string Version { get; } = localizer.Get("manualCheck.version");

    public string Given { get; } = localizer.Get("manualCheck.given");

    public string Do { get; } = localizer.Get("manualCheck.do");

    public string See { get; } = localizer.Get("manualCheck.see");

    public string SeeShort { get; } = localizer.Get("manualCheck.seeShort");

    public string NoEvidence { get; } = localizer.Get("manualCheck.noEvidence");

    public string OpenFolder { get; } = localizer.Get("manualCheck.openFolder");

    public string OpenFile { get; } = localizer.Get("manualCheck.openFile");

    public string Pass { get; } = localizer.Get("manualCheck.pass");

    public string Fail { get; } = localizer.Get("manualCheck.fail");

    public string Undo { get; } = localizer.Get("manualCheck.undo");

    public string Seen { get; } = localizer.Get("manualCheck.seen");

    public string SeenRequired { get; } = localizer.Get("manualCheck.seenRequired");

    public string SeenExample { get; } = localizer.Get("manualCheck.seenExample");

    public string Cancel { get; } = localizer.Get("manualCheck.cancel");

    public string Send { get; } = localizer.Get("manualCheck.send");

    public string Rejudge { get; } = localizer.Get("manualCheck.rejudge");

    public string Keep { get; } = localizer.Get("manualCheck.keep");

    public string StaleTitle { get; } = localizer.Get("manualCheck.stale");

    public string Close { get; } = localizer.Get("manualCheck.close");

    public string Retry { get; } = localizer.Get("manualCheck.retry");

    public string TellAgain { get; } = localizer.Get("manualCheck.handoff.again");

    public string StartAgent { get; } = localizer.Get("manualCheck.handoff.start");

    public string StartAgentInstead { get; } = localizer.Get("manualCheck.handoff.startInstead");
}
