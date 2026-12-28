using System.Windows.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// Workspace w1 of the bench, open on its content, whose lead works and starts agents. Everything a test says here goes to
/// the hub as claude's stream gives it.
/// </summary>
public sealed class StageScene
{
    public const string Id = "w1";
    public const string Ui = "7e5a0000-1111-2222-3333-444455556666";
    public const string Art = "8e5a0000-1111-2222-3333-444455556666";
    public const string Term = "9e5a0000-1111-2222-3333-444455556666";

    private readonly AppBench _b;
    private readonly AgentTalk _talk;

    private StageScene(AppBench b, Guid session)
    {
        _b = b;
        Session = session;
        _talk = new AgentTalk(session, Hear, b.Time.GetUtcNow);
    }

    public Guid Session { get; }

    /// <summary>Runs a test with the workspace open and its lead at work.</summary>
    /// <param name="work">What sforge says about the workspace; w1 in phase implement without it.</param>
    /// <param name="hasClaude">True for a lead that runs in a claude of the app, which gets messages and stops.</param>
    public static void Run(Action<AppBench, StageScene> test, BenchWork? work = null, bool hasClaude = false, string? settings = null, Action<AppBench>? before = null) => AppBench.Alone(
        b =>
        {
            b.Put(AppBench.A, work ?? new BenchWork(Id));
            before?.Invoke(b);
        },
        b =>
        {
            var session = hasClaude ? default : b.Agent(AppBench.A, Id);
            b.Click("NavWorkspaces");
            b.Click("WorkspaceOpen-" + Id);
            b.WaitFor("DetailHeader");
            if (hasClaude)
            {
                b.Click("DetailShowChat");
                b.WaitFor("chat-composer");
                b.Type("chat-composer", "go");
                b.Click("chat-send");
                if (b.Shows("chat-confirm-yes"))
                {
                    // Another session runs in the workspace: the app asks first.
                    b.Click("chat-confirm-yes");
                }

                AppBench.Until(() => b.Claudes.Count == 1, "The start of claude");
                session = b.Claudes[0].SessionId;
                b.Click("DetailShowContent");
            }

            test(b, new StageScene(b, session));
        },
        settings);

    public static ListedSession Listed(string id, string role, AgentActivity activity) => new(id, activity, AppBench.Now) { Role = role };

    /// <summary>What a session that the app did not start wrote, some minutes after the start of the test.</summary>
    public static TimedEvent Wrote(ChatEvent e, double minutes = 0) => new(e, AppBench.Now.AddMinutes(minutes));

    /// <summary>The list again, with other sessions, cases or another phase.</summary>
    public void Put(BenchWork work) => _b.Put(AppBench.A, work);

    public void Hear(ChatEvent e)
    {
        _b.Hub.Apply(new ChatEventReceived(e, _b.Time.GetUtcNow()));
        ViewHost.Drain();
    }

    public void Start(string id, string name, string task, string? parent = null, bool background = true) => _talk.Start(id, name, task, parent, background);

    public void Command(string id, string description, string? output = null) => _talk.Command(id, description, output);

    public void Say(string? id, string text) => _talk.Say(id, text);

    public void Tool(string? id, string call, string command) => _talk.Tool(id, call, command);

    public void Result(string? id, string call, string output) => _talk.Result(id, call, output);

    public void Wait(string id, string command) => _talk.Wait(id, command);

    public void End(string id, string status = "completed") => _talk.End(id, status);

    /// <summary>The lead's turn ends while its agents may go on.</summary>
    public void EndTurn() => _talk.EndTurn();

    /// <summary>The lead's turn ends with this text.</summary>
    public void Stop(string text)
    {
        Say(null, text);
        Hear(new TurnCompleted(Session, "success", false, text, 0.1m, 0.1m));
    }

    public void Pass(double minutes) => _b.Pass(TimeSpan.FromMinutes(minutes));

    /// <summary>The lead asks two questions at once.</summary>
    public void AskTwo(string requestId = "q")
    {
        var ask = DecisionBench.AskOf(
            requestId,
            new AskedQuestion("Name", "Which name?", new("first"), new("second")),
            new AskedQuestion("Size", "Which size?", new("small"), new("large"))) with { SessionId = Session };
        _b.Hub.Apply(new PermissionRequested(ask, _b.Time.GetUtcNow()));
        ViewHost.Drain();
    }

    /// <summary>The agent <paramref name="id"/> wants to run a command that guard asks about.</summary>
    public void AskPermission(string id, string requestId = "p")
    {
        Tool(id, "tool-" + requestId, "Remove-Item x");
        var input = AgentTalk.Json(new { command = "Remove-Item x" });
        _b.Hub.Apply(new PermissionRequested(new PermissionAsked(Session, requestId, "Bash", "tool-" + requestId, input, PermissionRisk.Normal, [], null), _b.Time.GetUtcNow()));
        ViewHost.Drain();
    }

    public void Resolve(string requestId)
    {
        _b.Hub.Apply(new PermissionResolved(requestId, _b.Time.GetUtcNow()));
        ViewHost.Drain();
    }

    /// <summary>claude ended by itself.</summary>
    public void Crash(int exitCode = 1)
    {
        _b.Hub.Apply(new AgentSessionEnded(Session, false, exitCode, "Error: connect ETIMEDOUT", _b.Time.GetUtcNow()));
        ViewHost.Drain();
    }

    /// <summary>The usage limit ended the lead's turn; it resets at 01:30 (UTC, the zone of the test's clock).</summary>
    public void Limit()
    {
        Hear(new UsageLimitReached(Session, "five_hour", new DateTimeOffset(2026, 12, 20, 13, 30, 0, TimeSpan.Zero)));
        Hear(new TurnCompleted(Session, "success", true, "limit", 0.1m, 0.1m));
    }

    /// <summary>Opens 對話 and waits until it shows the lead's conversation.</summary>
    public void ShowChat()
    {
        _b.Click("DetailShowChat");
        _b.WaitForRightChat(_b.Claudes.Count > 0 ? "go" : AppBench.TalkOf(AppBench.A, Id));
    }

    /// <summary>What 對話 was sent since <paramref name="count"/> messages.</summary>
    public IReadOnlyList<BridgeMessage> Posted(int count) => [.. _b.RightPosted.Skip(count)];

    /// <summary>The result of sforge verify list: all agent cases pass but the failed ones.</summary>
    public static VerifyList Verified(IReadOnlyList<(string Id, string Level)> cases, params string[] failed) => DetailHarness.Verify(
        [.. cases.Select(c => c.Level == "manual" ? DetailHarness.NoResult(c.Id, c.Level) : DetailHarness.Result(c.Id, failed.Contains(c.Id) ? "FAIL" : "PASS", c.Level))]);

    /// <summary>13 agent cases, an auto and two manual ones.</summary>
    public static IReadOnlyList<(string Id, string Level)> Cases { get; } =
        [.. Enumerable.Range(1, 13).Select(n => ($"box.case{n}", "agent")), ("box.auto", "auto"), ("box.paste", "manual"), ("box.dark", "manual")];

    /// <summary>Presses a key at the focused element.</summary>
    public static void Press(Key key)
    {
        ViewHost.Press(key);
        ViewHost.Drain();
    }
}
