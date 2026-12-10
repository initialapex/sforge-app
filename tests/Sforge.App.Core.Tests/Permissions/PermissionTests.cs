using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Permissions;

public sealed class PermissionTests : IAsyncDisposable
{
    private const string Worktree = @"C:\work\repo\.claude\worktrees\20261210-demo";
    private const string Sforge = @"C:\tools\sforge.exe";

    // The envelopes sforge 0.2.0 printed for `sforge guard --command ... --json`.
    private const string GuardAsk =
        """{"exitCode":3,"message":"ask: [git-push-protected] Pushes to the protected branch 'develop'.","data":{"decision":"ask","findings":[{"rule":"git-push-protected","reason":"Pushes to the protected branch 'develop'."}]}}""";

    private const string GuardAllow =
        """{"exitCode":0,"message":"allow: the command may run without asking.","data":{"decision":"allow","findings":[]}}""";

    private static readonly Guid U = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb25");

    private readonly string _pipe = $"sforge-app-test-{Guid.NewGuid():N}";
    private readonly FakeProcessRunner _runner = new();
    private readonly EventLog<Sforge.App.Core.Chat.ChatEvent> _log = new();
    private readonly PermissionBroker _broker;
    private McpHarness? _harness;

    public PermissionTests()
    {
        _broker = new PermissionBroker(_pipe, _runner, TimeSpan.FromSeconds(15));
        _broker.PermissionAsked += (_, e) => _log.Add(e);
        _broker.PermissionWithdrawn += (_, e) => _log.Add(e);
    }

    public async ValueTask DisposeAsync()
    {
        if (_harness is not null)
        {
            await _harness.DisposeAsync();
        }

        await _broker.DisposeAsync();
    }

    private static bool IsGuard(ProcessRequest r) => r.FileName == Sforge && r.Arguments.FirstOrDefault() == "guard";

    private async Task<McpHarness> StartAsync(TimeProvider? time = null)
    {
        _broker.Start();
        _broker.Register(U, Worktree, Sforge);
        _harness = await McpHarness.StartAsync(new PermissionTool(_pipe, U, time ?? TimeProvider.System));
        return _harness;
    }

    private static void AssertJson(string expected, string actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), actual);

    [Fact]
    [Trait("AC", "permission.pipe-current-user")]
    public async Task Pipe_IsOpenToTheCurrentUserOnly()
    {
        _broker.Start();

        using var client = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(5000);

        var rules = client.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToList();
        var rule = Assert.Single(rules);
        Assert.Equal(AccessControlType.Allow, rule.AccessControlType);
        Assert.Equal(WindowsIdentity.GetCurrent().User, rule.IdentityReference);
        string[] others = ["S-1-1-0", "S-1-5-32-545", "S-1-5-11", "S-1-5-7"];
        Assert.DoesNotContain(rules, r => others.Contains(r.IdentityReference.Value));
    }

    [Fact]
    [Trait("AC", "permission.ask-allow")]
    public async Task Ask_CarriesGuardsReason_AndAllowReturnsTheInput()
    {
        _runner.On(IsGuard, FakeProcessRunner.Exited(3, GuardAsk));
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("Bash", """{"command":"git push origin develop"}""", "t1");
        var asked = await _log.WaitForAsync<PermissionAsked>();

        var guard = Assert.Single(_runner.Requests);
        Assert.Equal(Sforge, guard.FileName);
        Assert.Equal(["guard", "--command", "git push origin develop", "--cwd", Worktree, "--json"], guard.Arguments);
        Assert.Equal(U, asked.SessionId);
        Assert.Equal("Bash", asked.ToolName);
        Assert.Equal("t1", asked.ToolUseId);
        Assert.Equal("git push origin develop", asked.Input.GetProperty("command").GetString());
        Assert.Equal(PermissionRisk.Risky, asked.Risk);
        Assert.Equal([new GuardFinding("git-push-protected", "Pushes to the protected branch 'develop'.")], asked.Findings);

        Assert.True(_broker.Answer(asked.RequestId, PermissionAnswer.AllowOnce));
        AssertJson("""{"behavior":"allow","updatedInput":{"command":"git push origin develop"}}""", await call.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    [Trait("AC", "permission.ask-deny")]
    public async Task Deny_ReturnsTheDevelopersReason()
    {
        _runner.On(IsGuard, FakeProcessRunner.Exited(3, GuardAsk));
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("Bash", """{"command":"git push origin develop"}""", "t1");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        Assert.True(_broker.Answer(asked.RequestId, PermissionAnswer.Deny("Use git status instead.")));

        AssertJson("""{"behavior":"deny","message":"Use git status instead."}""", await call.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    [Trait("AC", "permission.ask-deny")]
    public async Task DenyWithoutReason_SaysTheDeveloperDenied()
    {
        _runner.On(IsGuard, FakeProcessRunner.Exited(3, GuardAsk));
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("Bash", """{"command":"git push origin develop"}""", "t1");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        Assert.True(_broker.Answer(asked.RequestId, PermissionAnswer.Deny(null)));

        AssertJson("""{"behavior":"deny","message":"The developer denied this tool call."}""", await call.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    [Trait("AC", "permission.risk")]
    public async Task GuardAllow_IsNormal()
    {
        _runner.On(IsGuard, FakeProcessRunner.Exited(0, GuardAllow));
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("Bash", """{"command":"echo hi > a.txt"}""", "t1");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        _broker.Answer(asked.RequestId, PermissionAnswer.AllowOnce);
        await call.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(PermissionRisk.Normal, asked.Risk);
        Assert.Empty(asked.Findings);
        Assert.Null(asked.Note);
    }

    [Fact]
    [Trait("AC", "permission.risk")]
    public async Task PowerShellCommand_IsCheckedByGuard()
    {
        _runner.On(IsGuard, FakeProcessRunner.Exited(0, GuardAllow));
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("PowerShell", """{"command":"Remove-Item x"}""", "t2");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        _broker.Answer(asked.RequestId, PermissionAnswer.AllowOnce);
        await call.WaitAsync(TimeSpan.FromSeconds(10));

        var guard = Assert.Single(_runner.Requests);
        Assert.Equal(["guard", "--command", "Remove-Item x", "--cwd", Worktree, "--json"], guard.Arguments);
        Assert.Equal(PermissionRisk.Normal, asked.Risk);
    }

    [Fact]
    [Trait("AC", "permission.risk")]
    public async Task OtherTool_IsNormalWithoutGuard()
    {
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("Write", """{"file_path":"C:\\work\\a.txt","content":"x"}""", "t3");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        _broker.Answer(asked.RequestId, PermissionAnswer.AllowOnce);
        await call.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Empty(_runner.Requests);
        Assert.Equal("Write", asked.ToolName);
        Assert.Equal(PermissionRisk.Normal, asked.Risk);
        Assert.Empty(asked.Findings);
        Assert.Null(asked.Note);
    }

    public static TheoryData<string, string> GuardFailures => new()
    {
        { "not-started", $"sforge guard could not check: {Sforge} could not be started." },
        { "timed-out", $"sforge guard could not check: {Sforge} timed out after 15 s." },
        { "no-envelope", "sforge guard could not check: boom" },
    };

    [Theory]
    [MemberData(nameof(GuardFailures))]
    [Trait("AC", "permission.risk")]
    public async Task GuardThatCannotCheck_IsRiskyWithANote(string failure, string note)
    {
        switch (failure)
        {
            case "timed-out":
                _runner.On(IsGuard, FakeProcessRunner.TimedOut);
                break;
            case "no-envelope":
                _runner.On(IsGuard, FakeProcessRunner.Exited(1, "boom"));
                break;
        }

        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("Bash", """{"command":"git push origin develop"}""", "t4");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        _broker.Answer(asked.RequestId, PermissionAnswer.Deny(null));
        await call.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(PermissionRisk.Risky, asked.Risk);
        Assert.Equal(note, asked.Note);
    }

    [Fact]
    [Trait("AC", "permission.progress")]
    public async Task Waiting_SendsProgressEvery60Seconds()
    {
        var time = new FakeTimeProvider();
        _runner.On(IsGuard, FakeProcessRunner.Exited(0, GuardAllow));
        var mcp = await StartAsync(time);
        var progress = new ProgressLog();

        var call = mcp.ApproveAsync("Bash", """{"command":"echo hi > a.txt"}""", "t5", progress);
        var asked = await _log.WaitForAsync<PermissionAsked>();

        // Let the tool arm its timer (real time), then move the simulated clock.
        await Task.Delay(300);
        time.Advance(TimeSpan.FromSeconds(59));
        await Task.Delay(500);
        Assert.Empty(progress.Values);

        time.Advance(TimeSpan.FromSeconds(1));
        await WaitUntil(() => progress.Values.Count >= 1);
        Assert.Equal(1, progress.Values[0].Progress);

        time.Advance(TimeSpan.FromSeconds(60));
        await WaitUntil(() => progress.Values.Count >= 2);
        Assert.Equal(2, progress.Values[1].Progress);

        _broker.Answer(asked.RequestId, PermissionAnswer.AllowOnce);
        await call.WaitAsync(TimeSpan.FromSeconds(10));
        time.Advance(TimeSpan.FromSeconds(120));
        await Task.Delay(500);
        Assert.Equal(2, progress.Values.Count);
    }

    [Fact]
    [Trait("AC", "permission.app-unreachable")]
    public async Task NoApp_DeniesWithinFiveSeconds()
    {
        // No broker listens on this pipe.
        _harness = await McpHarness.StartAsync(new PermissionTool($"sforge-app-test-{Guid.NewGuid():N}", U, TimeProvider.System));
        var clock = Stopwatch.StartNew();

        var text = await _harness.ApproveAsync("Bash", """{"command":"echo hi"}""", "t6").WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"took {clock.Elapsed}");
        AssertJson("""{"behavior":"deny","message":"sforge-app is not running, so the developer cannot be asked."}""", text);
    }

    [Fact]
    [Trait("AC", "permission.withdrawn")]
    public async Task CancelledCall_IsWithdrawn_AndALateAnswerIsRefused()
    {
        _runner.On(IsGuard, FakeProcessRunner.Exited(0, GuardAllow));
        var mcp = await StartAsync();
        using var cancel = new CancellationTokenSource();

        var call = mcp.ApproveAsync("Bash", """{"command":"echo hi > a.txt"}""", "t7", cancellationToken: cancel.Token);
        var asked = await _log.WaitForAsync<PermissionAsked>();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);

        var withdrawn = await _log.WaitForAsync<PermissionWithdrawn>();
        Assert.Equal(U, withdrawn.SessionId);
        Assert.Equal(asked.RequestId, withdrawn.RequestId);
        Assert.False(_broker.Answer(asked.RequestId, PermissionAnswer.AllowOnce));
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
