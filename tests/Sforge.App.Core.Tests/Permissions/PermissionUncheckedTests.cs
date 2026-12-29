using System.Text.Json;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Permissions;

/// <summary>What the broker says about a tool that guard does not check (unchecked-tools), over the real pipe.</summary>
public sealed class PermissionUncheckedTests : IAsyncDisposable
{
    private const string Sforge = @"C:\tools\sforge.exe";
    private const string Worktree = @"C:\work\repo\.claude\worktrees\w1";

    private static readonly Guid U = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb26");

    private readonly string _pipe = $"sforge-app-test-{Guid.NewGuid():N}";
    private readonly FakeProcessRunner _runner = new();
    private readonly EventLog<Sforge.App.Core.Chat.ChatEvent> _log = new();
    private readonly PermissionBroker _broker;
    private McpHarness? _harness;

    public PermissionUncheckedTests()
    {
        _broker = new PermissionBroker(_pipe, _runner, TimeSpan.FromSeconds(15));
        _broker.PermissionAsked += (_, e) => _log.Add(e);
    }

    public async ValueTask DisposeAsync()
    {
        if (_harness is not null)
        {
            await _harness.DisposeAsync();
        }

        await _broker.DisposeAsync();
    }

    private async Task<PermissionAsked> AskAsync(string tool, string input)
    {
        _broker.Start();
        _broker.Register(U, Worktree, Sforge);
        _harness = await McpHarness.StartAsync(new PermissionTool(_pipe, U, TimeProvider.System));
        var call = _harness.ApproveAsync(tool, input, "t1");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        _broker.Answer(asked.RequestId, PermissionAnswer.AllowOnce);
        await call.WaitAsync(TimeSpan.FromSeconds(10));
        return asked;
    }

    [Theory]
    [Trait("AC", "permission-card.unchecked")]
    [InlineData("Edit", """{"file_path":"C:\\work\\a.txt","old_string":"x","new_string":"y"}""")]
    [InlineData("mcp__mail__send_message", """{"to":"a@example.com"}""")]
    public async Task AToolGuardDoesNotCheck_IsUnchecked_AndKeepsItsSessionRule(string tool, string input)
    {
        var asked = await AskAsync(tool, input);

        Assert.Equal(PermissionRisk.Unchecked, asked.Risk);
        Assert.Equal(new SessionRule(tool, null), asked.SessionRule);
        Assert.Equal(Worktree, asked.WorkingDirectory);
        Assert.Empty(_runner.Requests);
    }

    [Fact]
    [Trait("AC", "permission-card.unchecked")]
    public void TheRuleOfAnUncheckedTool_IsTheWholeTool()
    {
        using var input = JsonDocument.Parse("""{"file_path":"a.txt"}""");

        Assert.Equal(new SessionRule("Write", null), SessionRules.For("Write", input.RootElement, PermissionRisk.Unchecked));
    }
}
