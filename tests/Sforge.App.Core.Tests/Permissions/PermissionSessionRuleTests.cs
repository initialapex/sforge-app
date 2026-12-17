using System.Text.Json.Nodes;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Permissions;

/// <summary>
/// "Allow for this session" over the real MCP protocol and a real pipe (allow-for-session, session-rule-wire): the
/// broker offers the request's rule, and the tool hands the rule to claude as <c>updatedPermissions</c>.
/// </summary>
public sealed class PermissionSessionRuleTests : IAsyncDisposable
{
    private const string Worktree = @"C:\work\repo\.claude\worktrees\20261210-demo";
    private const string Sforge = @"C:\tools\sforge.exe";

    // The envelope sforge 0.2.0 printed for `sforge guard --command ... --json` on a command that may run.
    private const string GuardAllow =
        """{"exitCode":0,"message":"allow: the command may run without asking.","data":{"decision":"allow","findings":[]}}""";

    private static readonly Guid U = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb25");

    private readonly string _pipe = $"sforge-app-test-{Guid.NewGuid():N}";
    private readonly FakeProcessRunner _runner = new();
    private readonly EventLog<ChatEvent> _log = new();
    private readonly PermissionBroker _broker;
    private McpHarness? _harness;

    public PermissionSessionRuleTests()
    {
        _broker = new PermissionBroker(_pipe, _runner, TimeSpan.FromSeconds(15));
        _broker.PermissionAsked += (_, e) => _log.Add(e);
        _runner.On(r => r.FileName == Sforge && r.Arguments.FirstOrDefault() == "guard", FakeProcessRunner.Exited(0, GuardAllow));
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
        _broker.Register(U, Worktree, Sforge);
        _harness = await McpHarness.StartAsync(new PermissionTool(_pipe, U, TimeProvider.System));
        return _harness;
    }

    private static void AssertJson(string expected, string actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), actual);

    [Fact]
    [Trait("AC", "permission.allow-session")]
    public async Task AllowForSession_GivesClaudeThePrefixRule()
    {
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("Bash", """{"command":"mkdir a"}""", "t1");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        Assert.True(_broker.Answer(asked.RequestId, PermissionAnswer.AllowForSession(new SessionRule("Bash", "mkdir *"))));

        AssertJson(
            """{"behavior":"allow","updatedInput":{"command":"mkdir a"},"updatedPermissions":[{"type":"addRules","behavior":"allow","destination":"session","rules":[{"toolName":"Bash","ruleContent":"mkdir *"}]}]}""",
            await call.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    [Trait("AC", "permission.allow-session")]
    public async Task AllowForSessionOfAWholeTool_HasNoRuleContent()
    {
        var mcp = await StartAsync();
        const string input = """{"file_path":"C:\\work\\a.txt","old_string":"x","new_string":"y"}""";

        var call = mcp.ApproveAsync("Edit", input, "t2");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        Assert.True(_broker.Answer(asked.RequestId, PermissionAnswer.AllowForSession(new SessionRule("Edit", null))));

        AssertJson(
            $$"""{"behavior":"allow","updatedInput":{{input}},"updatedPermissions":[{"type":"addRules","behavior":"allow","destination":"session","rules":[{"toolName":"Edit"}]}]}""",
            await call.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    // Unchanged from before this task: green from the start, it keeps allow once free of session rules.
    [Fact]
    [Trait("AC", "permission.allow-session")]
    public async Task AllowOnce_HasNoUpdatedPermissions()
    {
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("Bash", """{"command":"mkdir a"}""", "t3");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        Assert.True(_broker.Answer(asked.RequestId, PermissionAnswer.AllowOnce));

        AssertJson("""{"behavior":"allow","updatedInput":{"command":"mkdir a"}}""", await call.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    // The inbox card offers the rule the broker put on the request (permission.session-offer step 1).
    [Fact]
    [Trait("AC", "permission.session-offer")]
    public async Task NormalBashRequest_CarriesItsSessionRule()
    {
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("Bash", """{"command":"git commit -m x"}""", "t4");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        _broker.Answer(asked.RequestId, PermissionAnswer.AllowOnce);
        await call.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(PermissionRisk.Normal, asked.Risk);
        Assert.Equal(new SessionRule("Bash", "git commit *"), asked.SessionRule);
    }
}
