using System.Diagnostics;
using System.Text.Json;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Permissions;

/// <summary>The open_task tool as claude calls it: over MCP and the app's pipe (tool-interface, open-task-allowed).</summary>
public sealed class OpenTaskToolTests : IAsyncDisposable
{
    private static readonly Guid Caller = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb25");
    private static readonly Guid Opened = Guid.Parse("0be70000-0000-4000-8000-000000000001");

    private readonly string _pipe = $"sforge-app-test-{Guid.NewGuid():N}";
    private readonly PermissionBroker _broker;
    private readonly FakeTaskOpener _tasks = new();
    private readonly List<PermissionAsked> _asked = [];
    private McpHarness? _harness;

    public OpenTaskToolTests()
    {
        _broker = new PermissionBroker(_pipe, new FakeProcessRunner(), TimeSpan.FromSeconds(15)) { Tasks = _tasks };
        _broker.PermissionAsked += (_, e) =>
        {
            _asked.Add(e);
            _broker.Answer(e.RequestId, PermissionAnswer.Deny("asked"));
        };
    }

    public async ValueTask DisposeAsync()
    {
        if (_harness is not null)
        {
            await _harness.DisposeAsync();
        }

        await _broker.DisposeAsync();
    }

    private async Task<McpHarness> StartAsync(bool registered = true)
    {
        _broker.Start();
        if (registered)
        {
            _broker.Register(Caller, @"C:\work\repo", @"C:\tools\sforge.exe");
        }

        return _harness = await McpHarness.StartAsync(new PermissionTool(_pipe, Caller, TimeProvider.System));
    }

    [Fact]
    [Trait("AC", "open-task.mcp")]
    public async Task TheServer_OffersApproveAndOpenTask()
    {
        var mcp = await StartAsync();

        Assert.Equal(["approve", "open_task"], (await mcp.ToolNamesAsync()).Order(StringComparer.Ordinal));
    }

    [Fact]
    [Trait("AC", "open-task.mcp")]
    public async Task ACall_ReachesTheApp_WithItsCaller_AndGetsTheNewSessionBack()
    {
        _tasks.Result = new OpenTaskResult(Opened, @"C:\work\cli", null);
        var mcp = await StartAsync();

        var result = await mcp.OpenTaskAsync("加上選項\n第二行", "cli");

        Assert.Equal([(Caller, "加上選項\n第二行", "cli")], _tasks.Calls);
        Assert.True(result.GetProperty("opened").GetBoolean());
        Assert.Equal(Opened, result.GetProperty("session").GetGuid());
        Assert.Equal(@"C:\work\cli", result.GetProperty("repository").GetString());
        Assert.Empty(_asked);
    }

    [Fact]
    [Trait("AC", "open-task.mcp")]
    public async Task ARefusal_GivesTheReason()
    {
        _tasks.Result = new OpenTaskResult(null, null, "not in the group");
        var mcp = await StartAsync();

        var result = await mcp.OpenTaskAsync("x");

        Assert.Equal([(Caller, "x", null)], _tasks.Calls);
        Assert.False(result.GetProperty("opened").GetBoolean());
        Assert.Equal("not in the group", result.GetProperty("error").GetString());
    }

    [Fact]
    [Trait("AC", "open-task.mcp")]
    public async Task WithoutTheApp_ItSaysSoWithinFiveSeconds()
    {
        // No broker listens on this pipe.
        _harness = await McpHarness.StartAsync(new PermissionTool($"sforge-app-test-{Guid.NewGuid():N}", Caller, TimeProvider.System));
        var clock = Stopwatch.StartNew();

        var result = await _harness.OpenTaskAsync("x");

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"took {clock.Elapsed}");
        Assert.False(result.GetProperty("opened").GetBoolean());
        Assert.Contains("not running", result.GetProperty("error").GetString(), StringComparison.Ordinal);
    }

    // Modes that ask for everything call approve for open_task too: the app allows it without the developer.
    [Fact]
    [Trait("AC", "open-task.mcp")]
    public async Task ThePermissionPromptForOpenTask_IsAllowedAtOnce_AndAnyOtherToolStillAsks()
    {
        var mcp = await StartAsync();

        var own = await mcp.ApproveAsync("mcp__sforge_app__open_task", """{"request":"x"}""", "t1").WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Empty(_asked);
        var other = await mcp.ApproveAsync("mcp__other__open_task", """{"request":"x"}""", "t2").WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("allow", BehaviorOf(own));
        Assert.Equal("deny", BehaviorOf(other));
        Assert.Equal("mcp__other__open_task", Assert.Single(_asked).ToolName);
    }

    [Fact]
    [Trait("AC", "open-task.refused")]
    public async Task ACallerTheAppDidNotStart_IsRefused()
    {
        var mcp = await StartAsync(registered: false);

        var result = await mcp.OpenTaskAsync("x");

        Assert.False(result.GetProperty("opened").GetBoolean());
        Assert.Empty(_tasks.Calls);
    }

    private static string? BehaviorOf(string json)
    {
        using var answer = JsonDocument.Parse(json);
        return answer.RootElement.GetProperty("behavior").GetString();
    }

    private sealed class FakeTaskOpener : ITaskOpener
    {
        public OpenTaskResult Result { get; set; } = new(Opened, @"C:\work\repo", null);

        public List<(Guid Caller, string Request, string? Repository)> Calls { get; } = [];

        public Task<OpenTaskResult> OpenTaskAsync(Guid caller, string request, string? repository, CancellationToken cancellationToken = default)
        {
            Calls.Add((caller, request, repository));
            return Task.FromResult(Result);
        }
    }
}
