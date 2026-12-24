using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Services;

namespace Sforge.App.Tests.Fakes;

/// <summary>Records what the inbox asks of the app's agent sessions.</summary>
public sealed class FakeAgentSessions : IAgentSessions
{
    public List<(string WorkspaceId, ClaudeSessionSpec Spec)> Started { get; } = [];

    public List<Guid> Restarts { get; } = [];

    public List<(string RequestId, PermissionAnswer Answer)> Answers { get; } = [];

    public Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default)
    {
        Started.Add((workspaceId, spec));
        return Task.CompletedTask;
    }

    public Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        Restarts.Add(sessionId);
        return Task.CompletedTask;
    }

    public bool AnswerPermission(string requestId, PermissionAnswer answer)
    {
        Answers.Add((requestId, answer));
        return true;
    }

    /// <summary>The workspaces whose session was ended, in order.</summary>
    public List<string> EndedWorkspaces { get; } = [];

    /// <summary>Called with "end:&lt;workspace id&gt;" when a workspace's session is ended, so a test can see the order of calls.</summary>
    public Action<string>? OnCall { get; set; }

    public Task EndWorkspaceSessionAsync(string workspaceId, CancellationToken cancellationToken = default)
    {
        EndedWorkspaces.Add(workspaceId);
        OnCall?.Invoke("end:" + workspaceId);
        return Task.CompletedTask;
    }
}

/// <summary>Records closes; <see cref="Result"/> is what each close answers (null = closed).</summary>
public sealed class FakeWorkspaceCloser : IWorkspaceCloser
{
    public List<(string Repository, string ExePath)> Used { get; } = [];

    public List<string> Closed { get; } = [];

    public string? Result { get; set; }

    public void Use(string repository, string exePath) => Used.Add((repository, exePath));

    public Task<UncommittedFiles> ReadUncommittedAsync(string worktree, CancellationToken cancellationToken = default) =>
        Task.FromResult(new UncommittedFiles([], null));

    public Task<string?> CloseAsync(string workspaceId, CancellationToken cancellationToken = default)
    {
        Closed.Add(workspaceId);
        return Task.FromResult(Result);
    }
}

/// <summary>Records what the window asks of the merge source.</summary>
public sealed class FakeMergeSource : IMergeSource
{
    public List<string> Opened { get; } = [];

    public int Checks { get; private set; }

    public Task OpenAsync(string repository, CancellationToken cancellationToken = default)
    {
        Opened.Add(repository);
        return Task.CompletedTask;
    }

    public Task CheckAsync(CancellationToken cancellationToken = default)
    {
        Checks++;
        return Task.CompletedTask;
    }
}

/// <summary>Records the folders opened in File Explorer.</summary>
public sealed class FakeFolderOpener : IFolderOpener
{
    public List<string> Opened { get; } = [];

    public void Open(string folder) => Opened.Add(folder);
}

/// <summary>
/// Records the Snackbar messages: a plain one in <see cref="Shown"/>, one with an action in <see cref="WithAction"/>
/// (with the default 8 s when no duration is given).
/// </summary>
public sealed class FakeNotifications : INotificationService
{
    public List<string> Shown { get; } = [];

    public List<ShownAction> WithAction { get; } = [];

    public void Show(string message) => Shown.Add(message);

    public void Show(string message, string actionLabel, Action action) =>
        Show(message, actionLabel, action, TimeSpan.FromSeconds(8));

    public void Show(string message, string actionLabel, Action action, TimeSpan duration) =>
        WithAction.Add(new ShownAction(message, actionLabel, action, duration));
}

/// <summary>A Snackbar message with an action, as <see cref="FakeNotifications"/> recorded it.</summary>
public sealed record ShownAction(string Message, string ActionLabel, Action Action, TimeSpan Duration)
{
    public string ActionText => ActionLabel;

    public void Deconstruct(out string message, out string actionLabel, out Action action)
    {
        message = Message;
        actionLabel = ActionLabel;
        action = Action;
    }
}

public sealed class FakeRelauncher : IAppRelauncher
{
    public List<IReadOnlyList<string>> Launches { get; } = [];

    public void Relaunch(IReadOnlyList<string> arguments) => Launches.Add(arguments);
}

/// <summary>
/// Puts the hub of the inbox cases together through its inputs: w1 waiting with app session S1 running and
/// permissions P1 (Risky, force push) and P2 (Normal); w2 with S2 failed (exit 1, stderr <c>boom</c>); w3 waiting in a
/// terminal, last update 8 minutes ago, nothing else; w4 (20261209-device-refresh) waiting with Open a, b, and c
/// after b; w5 in verify with manual m1 not ok, manual m2 ok and auto x not ok; w6 in pr and merged (base develop);
/// w7 waiting in a terminal with one Open entry.
/// </summary>
public sealed class InboxHub
{
    public const string Repo = @"C:\work\repo";

    public static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.FromHours(8));

    public static readonly Guid S1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid S2 = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static readonly WorkspaceInfo W1 = Ws("20261211-w1", "implement", AgentActivity.Waiting, Now.AddMinutes(-1));
    public static readonly WorkspaceInfo W2 = Ws("20261211-w2", "implement", AgentActivity.Idle, Now.AddMinutes(-2));
    public static readonly WorkspaceInfo W3 = Ws("20261211-w3", "implement", AgentActivity.Waiting, Now.AddMinutes(-8));
    public static readonly WorkspaceInfo W4 = Ws("20261209-device-refresh", "spec", AgentActivity.Waiting, Now.AddMinutes(-3)) with { Title = "裝置重新連線後清單沒有更新" };
    public static readonly WorkspaceInfo W5 = Ws("20261211-w5", "verify", AgentActivity.Idle, null);
    public static readonly WorkspaceInfo W6 = Ws("20261211-w6", "pr", AgentActivity.Idle, null);
    public static readonly WorkspaceInfo W7 = Ws("20261211-w7", "spec", AgentActivity.Waiting, Now.AddMinutes(-4));

    public static readonly OpenView CardA = new(
        "a",
        "裝置離線要怎麼判斷？",
        ["一段時間沒收到心跳", "驅動程式發出的斷線事件"],
        "一段時間沒收到心跳",
        "只有 USB 裝置會觸發驅動的斷線事件。",
        null,
        null,
        null,
        new Dictionary<string, string>());

    public static readonly OpenView CardB = Open("b", "多久沒有心跳算離線？", ["10 s", "30 s"]);
    public static readonly OpenView CardC = Open("c", "離線後要不要通知？", ["要", "不要"], after: "b");
    public static readonly OpenView CardQ = Open("q", "要不要保留舊設定？", ["保留", "不保留"]);

    public static readonly PermissionAsked P1 = Ask(S1, "p1", "git push --force origin feat/x", PermissionRisk.Risky,
        new GuardFinding("git-push-force", "Force push rewrites history."));

    public static readonly PermissionAsked P2 = Ask(S1, "p2", "dotnet add package X", PermissionRisk.Normal);

    public ForgeHub Hub { get; } = new(null);

    public static WorkspaceInfo Ws(string id, string phase, AgentActivity activity, DateTimeOffset? updated) =>
        new(id, "Title " + id, "feat", phase, "feat/" + id, Repo + @"\.claude\worktrees\" + id, activity, updated);

    public static OpenView Open(string name, string question, string[] options, string? after = null) =>
        new(name, question, options, options[0], "why " + name, null, after, null, new Dictionary<string, string>());

    public static ReqView Req(params OpenView[] open) => new(
        @"C:\w\.sforge\req.md",
        new Dictionary<string, string> { ["base"] = "develop" },
        "goal",
        [],
        [],
        open,
        new ProgressView([], null, 0, 0));

    public static CaseVerification Manual(string id, bool ok) =>
        new(id, "manual", ok ? new LatestResult("PASS", "head", "developer", null, null, Now) : null, ok, ok, ok ? null : "not verified");

    public static VerifyList Verify(params CaseVerification[] cases) => new("head", cases, new VerifySummary(cases.Length, 0, 0, 0, 0, 0));

    public static PermissionAsked Ask(Guid session, string requestId, string command, PermissionRisk risk, params GuardFinding[] findings)
    {
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { command }));
        return new PermissionAsked(session, requestId, "Bash", "tool-" + requestId, input.RootElement.Clone(), risk, findings, null);
    }

    public void OpenRepository() => Hub.Apply(new RepositoryOpened(Repo, Now));

    public void List(params WorkspaceInfo[] workspaces) => Hub.Apply(new WorkspacesListed(workspaces, Now));

    public void Read(WorkspaceInfo workspace, ReqView? req = null, VerifyList? verify = null) =>
        Hub.Apply(new DetailsRead(workspace.Id, req ?? Req(), verify ?? Verify(), Now));

    /// <summary>The whole hub of inbox.sections: 9 items.</summary>
    public InboxHub Sections()
    {
        OpenRepository();
        List(W1, W2, W3, W4, W5, W6, W7);
        Read(W1);
        Read(W2);
        Read(W3);
        Read(W4, Req(CardA, CardB, CardC));
        Read(W5, verify: Verify(Manual("m1", ok: false), Manual("m2", ok: true), new CaseVerification("x", "auto", null, false, false, "not verified")));
        Read(W6);
        Read(W7, Req(CardQ));
        Hub.Apply(new AgentSessionOpened(S1, W1.Id, W1.Id + "-lead", Now.AddMinutes(-10)));
        Hub.Apply(new AgentSessionOpened(S2, W2.Id, W2.Id + "-lead", Now.AddMinutes(-10)));
        Hub.Apply(new AgentSessionEnded(S2, false, 1, "boom", Now.AddMinutes(-5)));
        Hub.Apply(new PermissionRequested(P1, Now.AddMinutes(-2)));
        Hub.Apply(new PermissionRequested(P2, Now.AddMinutes(-1)));
        Hub.Apply(new MergesChecked([W6.Id], Now));
        return this;
    }
}
