using System.IO;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Theming;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// A group of the repositories <see cref="A"/> (current at first) and <see cref="B"/>, which both have a workspace
/// <see cref="Id"/>, with the app's real agent sessions, abandoner and closer over fake processes. A test starts an
/// action in A, holds it, switches to B (<see cref="Switch"/>), and lets it go on.
/// </summary>
public sealed class SwitchHarness : IDisposable
{
    public const string A = @"C:\work\a";
    public const string B = @"C:\work\b";
    public const string Id = "20261219-guard";
    public static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.FromHours(8));

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());

    public SwitchHarness(string phase = "implement", int asks = 2)
    {
        Sessions = new AgentSessions(Hub, spec => Add(new HeldClaude(spec) { SendGate = SendGate, StopGate = StopGate, StartError = StartError }), new NoPermissions(), Time);
        Abandoner = new WorkspaceAbandoner(Runner, new FakeWorkspaceSource());
        Closer = new WorkspaceCloser(Runner, new FakeWorkspaceSource());
        Hub.Apply(new GroupOpened([A, B], Now));
        Switch(A);
        Hub.Apply(new WorkspacesListed([Ws(A, phase)], Now));
        var detail = GroupHarness.Asks(Id, asks);
        Hub.Apply(new DetailsRead(Id, detail.Req, detail.Verify, Now));
        Hub.Apply(new MergesChecked(phase == "pr" ? [Id] : [], Now));
        Hub.Apply(new RepositoryRead(B, [Ws(B, phase)], true, Now, null, new Dictionary<string, WorkspaceDetail> { [Id] = detail }, phase == "pr" ? [Id] : [], Now));
        _theme.Start();
        Panel = new ChatPanelViewModel(_theme, Localizer, Hub, Sessions, Sessions, new FakeLinkOpener(), Time, right: Right);
        Panel.Attach(Page);
        Page.Receive(new ReadyMessage());
        Page.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
    }

    public ForgeHub Hub { get; } = new(null);

    public FakeTimeProvider Time { get; } = new(Now);

    public Localizer Localizer { get; } = new(AppLocale.TraditionalChinese);

    public ThemeService Theme => _theme;

    public HeldRunner Runner { get; } = new();

    public List<HeldClaude> Claudes { get; } = [];

    /// <summary>Holds the first message of each claude created from now on until it completes.</summary>
    public TaskCompletionSource? SendGate { get; set; }

    public TaskCompletionSource? StopGate { get; set; }

    public Exception? StartError { get; set; }

    public AgentSessions Sessions { get; }

    public WorkspaceAbandoner Abandoner { get; }

    public WorkspaceCloser Closer { get; }

    public FakeNotifications Notifications { get; } = new();

    public FakeNavigationService Navigation { get; } = new();

    public FakeWebBridge Page { get; } = new();

    public ChatPanelViewModel Panel { get; }

    /// <summary>What stands beside the workspace list.</summary>
    public RightSide Right { get; } = new();

    /// <summary>The head the chat panel shows now.</summary>
    public HeaderView Header => Page.Posted.Select(m => m switch
    {
        ConversationMessage c => c.Header,
        HeaderMessage h => h.Header,
        _ => null,
    }).Last(h => h is not null)!;

    public static string Exe(string repository) => repository + @"\sforge.exe";

    public static WorkspaceInfo Ws(string repository, string phase = "implement", string id = Id) =>
        GroupHarness.Ws(repository, id, phase) with { Title = Path.GetFileName(repository) + " " + id };

    /// <summary>What the window does when the developer makes a repository the current one.</summary>
    public void Switch(string repository)
    {
        Hub.Apply(new RepositoryOpened(repository, Now));
        Abandoner.Use(repository, Exe(repository));
        Closer.Use(repository, Exe(repository));
        Sessions.Use(Exe(repository), repository);
    }

    public ReviewDraft? DraftIn(string repository) => Hub.State.In(repository)!.Drafts.GetValueOrDefault(Id);

    public WorkspaceDetailViewModel DetailPage() =>
        new(
            Hub, new FakeWorkspaceDetailSource(), Navigation, new RecordingFolderOpener(), new FakeTerminalLauncher(), Localizer, Time, Panel, null,
            Sessions, Notifications, null, null, null, null, sessions: Sessions, closer: Closer);

    public void Dispose() => _theme.Dispose();

    private HeldClaude Add(HeldClaude claude)
    {
        Claudes.Add(claude);
        return claude;
    }

    private sealed class NoPermissions : IPermissionEvents
    {
        public event EventHandler<PermissionAsked>? PermissionAsked
        {
            add { }
            remove { }
        }

        public event EventHandler<PermissionWithdrawn>? PermissionWithdrawn
        {
            add { }
            remove { }
        }

        public bool Answer(string requestId, PermissionAnswer answer) => true;
    }
}

/// <summary>A claude whose messages and stop wait for the gates of the test.</summary>
public sealed class HeldClaude(ClaudeSessionSpec spec) : IClaudeSession
{
    private readonly TaskCompletionSource _completion = new();

    public event EventHandler<ChatEvent>? EventReceived;

    public ClaudeSessionSpec Spec { get; } = spec;

    public Guid SessionId => Spec.SessionId;

    public Task Completion => _completion.Task;

    public TaskCompletionSource? SendGate { get; init; }

    /// <summary>Holds the messages from now on.</summary>
    public TaskCompletionSource? NextGate { get; set; }

    public TaskCompletionSource? StopGate { get; init; }

    public Exception? StartError { get; init; }

    public List<string> Sent { get; } = [];

    public int Stops { get; private set; }

    public Task StartAsync(CancellationToken cancellationToken = default) =>
        StartError is null ? Task.CompletedTask : Task.FromException(StartError);

    public Task SendAsync(string text, CancellationToken cancellationToken = default)
    {
        Sent.Add(text);
        return (NextGate ?? SendGate)?.Task ?? Task.CompletedTask;
    }

    /// <summary>The tasks that were stopped, by claude's task id.</summary>
    public List<string> StoppedTasks { get; } = [];

    /// <summary>When set, a stop of a task fails with it.</summary>
    public string? StopTaskError { get; set; }

    public Task StopTaskAsync(string taskId, CancellationToken cancellationToken = default)
    {
        StoppedTasks.Add(taskId);
        return StopTaskError is { } reason ? Task.FromException(new StopTaskException(reason)) : Task.CompletedTask;
    }

    public int Interrupts { get; private set; }

    public int ModeChanges { get; private set; }

    public Task InterruptAsync(CancellationToken cancellationToken = default)
    {
        Interrupts++;
        return Task.CompletedTask;
    }

    public Task SetPermissionModeAsync(PermissionMode mode, CancellationToken cancellationToken = default)
    {
        ModeChanges++;
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        Stops++;
        if (StopGate is { } gate)
        {
            await gate.Task;
        }

        EventReceived?.Invoke(this, new SessionEnded(SessionId, true, 0, string.Empty));
        _completion.TrySetResult();
    }
}

/// <summary>Answers every process with <see cref="Answer"/>; <see cref="Gate"/> holds the runs until it completes.</summary>
public sealed class HeldRunner : IProcessRunner
{
    public List<ProcessRequest> Requests { get; } = [];

    /// <summary>The runs of sforge, as "repository exe arguments".</summary>
    public IEnumerable<(string? Repository, string Exe, string Command)> Cli =>
        Requests.Where(r => r.FileName != "git").Select(r => (r.WorkingDirectory, r.FileName, r.Arguments[0]));

    public TaskCompletionSource? Gate { get; set; }

    public string Answer { get; set; } = """{"exitCode":0,"message":"","data":{"id":"x","lostCommits":[]}}""";

    public async Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        if (Gate is { } gate)
        {
            await gate.Task;
        }

        return new ProcessResult(true, 0, request.FileName == "git" ? string.Empty : Answer, string.Empty, false);
    }
}
