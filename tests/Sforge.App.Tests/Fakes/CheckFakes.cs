using Sforge.App.Core.Checks;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Fakes;

/// <summary>A verdict the app wrote with the CLI.</summary>
public sealed record RecordedCheck(string? Repository, string Worktree, string CaseId, CheckVerdict Verdict, string Commit, string? Note);

/// <summary>Stands for <c>sforge verify record</c>: answers <see cref="Next"/>, and only when <see cref="Gate"/> completes if one is set.</summary>
public sealed class FakeCheckRecorder : ICheckRecorder
{
    public List<RecordedCheck> Calls { get; } = [];

    public CheckRecordResult Next { get; set; } = new(CheckRecordStatus.Recorded);

    public bool IsSupported { get; set; } = true;

    public TaskCompletionSource? Gate { get; set; }

    public void Use(string repository, string exePath)
    {
    }

    public Task<bool> IsSupportedAsync(string? repository, CancellationToken cancellationToken = default) => Task.FromResult(IsSupported);

    public async Task<CheckRecordResult> RecordAsync(
        string? repository, string worktree, string caseId, CheckVerdict verdict, string commit, string? note, CancellationToken cancellationToken = default)
    {
        Calls.Add(new RecordedCheck(repository, worktree, caseId, verdict, commit, note));
        var answer = Next;
        if (Gate is { } gate)
        {
            await gate.Task;
        }

        return answer;
    }
}

/// <summary>The handoff files in memory, by worktree.</summary>
public sealed class FakeCheckHandoffStore : ICheckHandoffStore
{
    private readonly Dictionary<string, CheckHandoff> _files = new(StringComparer.OrdinalIgnoreCase);

    public CheckHandoff Read(string worktree) => _files.GetValueOrDefault(worktree, CheckHandoff.None);

    public void Write(string worktree, CheckHandoff handoff) => _files[worktree] = handoff;
}

/// <summary>The evidence files by case id.</summary>
public sealed class FakeCheckEvidence : ICheckEvidence
{
    public Dictionary<string, IReadOnlyList<string>> ByCase { get; } = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Files(string worktree, string caseId) => ByCase.GetValueOrDefault(caseId, []);
}

/// <summary>A run of the run command that the test moves with <see cref="Now"/>.</summary>
public sealed class FakeProgramRun : IProgramRun
{
    public ProgramLook Now { get; set; } = new(false, true, null, string.Empty);

    public int Shown { get; private set; }

    public int AskedToClose { get; private set; }

    public int Stopped { get; private set; }

    public ProgramLook Look() => Now;

    public bool Show()
    {
        Shown++;
        return Now.HasWindow;
    }

    public void AskToClose() => AskedToClose++;

    public void Stop()
    {
        Stopped++;
        Now = Now with { HasWindow = false, HasProcesses = false, ExitCode = 1 };
    }

    public void Dispose()
    {
    }
}

/// <summary>Stands for cmd.exe: keeps what was started.</summary>
public sealed class FakeProgramLauncher : IProgramLauncher
{
    public List<(string Command, string Worktree)> Started { get; } = [];

    public List<FakeProgramRun> Runs { get; } = [];

    /// <summary>When set, nothing can be started.</summary>
    public string? Error { get; set; }

    public IProgramRun Start(string command, string worktree)
    {
        Started.Add((command, worktree));
        if (Error is { } error)
        {
            throw new System.IO.IOException(error);
        }

        Runs.Add(new FakeProgramRun());
        return Runs[^1];
    }
}

/// <summary>Workspace w1 in phase verify with manual cases, the fakes of its checks, and the desk that holds the cards.</summary>
public sealed class ChecksHarness
{
    public const string Id = "w1";
    public const string A = Head;
    public const string B = "2222222bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    public static readonly Guid Lead = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly string[] _cases;

    public ChecksHarness(params string[] cases)
    {
        _cases = cases.Length == 0 ? ["m1"] : cases;
        Desk = NewDesk();
    }

    public DetailHarness H { get; } = new();

    public FakeCheckRecorder Recorder { get; } = new();

    public FakeCheckHandoffStore Handoffs { get; } = new();

    public FakeCheckEvidence Evidence { get; } = new();

    public FakeConversations Conversations { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeProgramLauncher Programs { get; } = new();

    /// <summary>The project's run command, from the next <see cref="Read"/> on; null for none.</summary>
    public string? RunCommand { get; set; }

    public ManualCheckDesk Desk { get; }

    public static string Worktree => Ws(Id).Path;

    /// <summary>The desk of a new run of the app over the same files.</summary>
    public ManualCheckDesk NewDesk() => new(
        H.Hub, H.Details, Recorder, Handoffs, Evidence, Conversations, new RecordingFileOpener(), H.Folders, Clipboard,
        new Localizer(AppLocale.TraditionalChinese), H.Time, Programs);

    /// <summary>Lists w1, with the app's lead session when <paramref name="lead"/>, and reads its details at A.</summary>
    public ChecksHarness Listed(bool lead = true, AgentActivity terminal = AgentActivity.Idle, string phase = "verify")
    {
        H.List(Ws(Id, phase, terminal, terminal == AgentActivity.Idle ? null : Now));
        if (lead)
        {
            H.Hub.Apply(new AgentSessionOpened(Lead, Id, Id + "-lead", Now));
        }

        Read();
        return this;
    }

    /// <summary>The details are read at <paramref name="head"/>; a case not in <paramref name="results"/> has no result.</summary>
    public void Read(string head = A, params CaseVerification[] results)
    {
        var req = Req(cases: [.. _cases.Select(id => Case(id, "manual", "The app is open", ["Press save -> A check mark shows"], null))]);
        var all = _cases.Select(id => results.FirstOrDefault(r => r.Id == id) ?? NoResult(id, "manual")).ToArray();
        H.Hub.Apply(new DetailsRead(Id, req, new VerifyList(head, all, new VerifySummary(all.Length, 0, 0, 0, 0, 0)), H.Time.GetUtcNow())
        {
            Handoff = Handoffs.Read(Worktree),
            RunCommand = RunCommand,
        });
    }

    /// <summary>The checks of w1 as a screen that shows them has them.</summary>
    public ManualChecksViewModel Shown()
    {
        var checks = Desk.For(null, Id);
        checks.Enter();
        return checks;
    }

    /// <summary>The detail page with these checks, opened: phase verify opens 驗收.</summary>
    public WorkspaceDetailViewModel Page()
    {
        var page = new WorkspaceDetailViewModel(
            H.Hub, H.Details, H.Navigation, H.Folders, H.Terminal, new Localizer(AppLocale.TraditionalChinese), H.Time, null, null,
            Conversations, H.Notifications, null, null, null, null, checkDesk: Desk);
        page.Open(Id);
        page.IsShown = true;
        return page;
    }

    public void WaitForTheUndo() => H.Time.Advance(TimeSpan.FromSeconds(5));
}
