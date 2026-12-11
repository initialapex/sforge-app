using System.Diagnostics;
using System.Text.Json.Nodes;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Permissions;

/// <summary>A real broker and the permission tool over the real MCP protocol, feeding the hub through AgentSessions.</summary>
public sealed class PermissionInboxTests : IAsyncDisposable
{
    private const string Worktree = @"C:\work\repo\.claude\worktrees\20261211-x";
    private const string Sforge = @"C:\tools\sforge.exe";

    // The envelope sforge printed for `sforge guard --command "git push origin develop" --json`.
    private const string GuardAsk =
        """{"exitCode":3,"message":"ask: [git-push-protected] Pushes to the protected branch 'develop'.","data":{"decision":"ask","findings":[{"rule":"git-push-protected","reason":"Pushes to the protected branch 'develop'."}]}}""";

    private static readonly Guid S = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb25");

    private readonly string _pipe = $"sforge-app-test-{Guid.NewGuid():N}";
    private readonly FakeProcessRunner _runner = new();
    private readonly PermissionBroker _broker;
    private readonly ForgeHub _hub = new(null);
    private readonly FakeSessionLauncher _launcher = new();
    private readonly AgentSessions _sessions;
    private McpHarness? _harness;

    public PermissionInboxTests()
    {
        _runner.On(r => r.FileName == Sforge && r.Arguments.FirstOrDefault() == "guard", FakeProcessRunner.Exited(3, GuardAsk));
        _broker = new PermissionBroker(_pipe, _runner, TimeSpan.FromSeconds(15));
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("w1")], Now));
        _sessions = new AgentSessions(_hub, _launcher.Create, _broker, TimeProvider.System);
    }

    public async ValueTask DisposeAsync()
    {
        if (_harness is not null)
        {
            await _harness.DisposeAsync();
        }

        await _broker.DisposeAsync();
    }

    private async Task<McpHarness> StartAsync()
    {
        _broker.Start();
        await _sessions.StartAsync("w1", ClaudeSessionSpec.New(S, "20261211-x-lead", Worktree, Sforge));

        // The fake session does not register itself as the real one does.
        _broker.Register(S, Worktree, Sforge);
        _harness = await McpHarness.StartAsync(new PermissionTool(_pipe, S, TimeProvider.System));
        return _harness;
    }

    private static void AssertJson(string expected, string actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), actual);

    [Fact]
    [Trait("AC", "inbox.permission-live")]
    public async Task Ask_ShowsOnTheHub_AllowOnceAnswersTheCall_AndClearsIt()
    {
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("Bash", """{"command":"git push origin develop"}""", "t1");
        await WaitUntil(() => _hub.State.Permissions.Count == 1);

        var pending = Assert.Single(_hub.State.Permissions);
        Assert.Equal(S, pending.Ask.SessionId);
        Assert.Equal(PermissionRisk.Risky, pending.Ask.Risk);
        Assert.Equal([new GuardFinding("git-push-protected", "Pushes to the protected branch 'develop'.")], pending.Ask.Findings);
        Assert.Equal("git push origin develop", pending.Ask.Input.GetProperty("command").GetString());

        _sessions.AnswerPermission(pending.Ask.RequestId, PermissionAnswer.AllowOnce);

        AssertJson("""{"behavior":"allow","updatedInput":{"command":"git push origin develop"}}""", await call.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Empty(_hub.State.Permissions);
    }

    [Fact]
    [Trait("AC", "inbox.permission-live")]
    public async Task ClientThatGoesAway_WithdrawsThePermission()
    {
        var mcp = await StartAsync();
        using var cancel = new CancellationTokenSource();

        // claude cancels the call: the tool hangs up its pipe.
        var call = mcp.ApproveAsync("Bash", """{"command":"git push origin develop"}""", "t2", cancellationToken: cancel.Token);
        await WaitUntil(() => _hub.State.Permissions.Count == 1);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);

        await WaitUntil(() => _hub.State.Permissions.Count == 0);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(10))
            {
                throw new TimeoutException("The condition did not become true within 10 s.");
            }

            await Task.Delay(20);
        }
    }
}
