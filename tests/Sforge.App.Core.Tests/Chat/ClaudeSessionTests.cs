using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

public sealed class ClaudeSessionTests : IDisposable
{
    private const string Claude = "claude";
    private const string Worktree = @"C:\work\repo\.claude\worktrees\20261210-demo";
    private const string Sforge = @"C:\tools\sforge.exe";
    private const string AppExe = @"C:\apps\sforge-app\sforge-app.exe";
    private const string Pipe = "sforge-app-permission-777";
    private const string Name = "20261210-demo-lead";

    private static readonly Guid U = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb25");

    private readonly string _dataRoot = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly FakePermissionRegistry _permissions = new(Pipe);
    private readonly FakeEnvironmentSource _environment = new(
        ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: true), ClaudeProcessEnvironmentTests.RegistryNames);

    public void Dispose()
    {
        if (Directory.Exists(_dataRoot))
        {
            Directory.Delete(_dataRoot, recursive: true);
        }
    }

    private string McpConfigPath(Guid id) => Path.Combine(_dataRoot, "sessions", id.ToString(), "mcp.json");

    private string GuardSettingsPath(Guid id) => Path.Combine(_dataRoot, "sessions", id.ToString(), "settings.json");

    private ClaudeSessionLauncher Launcher(FakeInteractiveProcessStarter starter, TimeProvider? time = null) =>
        new(new ClaudeLaunchSettings(Claude, AppExe, _dataRoot), starter, _environment, _permissions, time ?? TimeProvider.System);

    private static (IClaudeSession Session, EventLog<ChatEvent> Log) Create(ClaudeSessionLauncher launcher, ClaudeSessionSpec spec)
    {
        var session = launcher.Create(spec);
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        return (session, log);
    }

    // The agreed list (chat-session.start-args): the permission mode follows the permission prompt tool; a spec that
    // names no mode starts in auto (default-mode); the guard settings follow the MCP config (guard-mechanism).
    private string[] StandardArguments(string sessionOption, Guid id, string mode = "auto") =>
    [
        "-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--include-partial-messages", "--forward-subagent-text",
        sessionOption, id.ToString(), "--name", Name, "--mcp-config", McpConfigPath(id), "--settings", GuardSettingsPath(id),
        "--permission-prompt-tool", "mcp__sforge_app__approve", "--permission-mode", mode,
    ];

    private static string Result(decimal total, string text = "done") =>
        new JsonObject
        {
            ["type"] = "result",
            ["subtype"] = "success",
            ["is_error"] = false,
            ["result"] = text,
            ["session_id"] = U.ToString(),
            ["total_cost_usd"] = total,
        }.ToJsonString();

    [Fact]
    [Trait("AC", "chat-session.start-args")]
    public async Task NewSession_StartsClaudeWithTheAgreedArguments()
    {
        var starter = new FakeInteractiveProcessStarter();
        var launcher = Launcher(starter);
        var (session, _) = Create(launcher, ClaudeSessionSpec.New(U, Name, Worktree, Sforge) with { PermissionMode = PermissionMode.AcceptEdits });

        await session.StartAsync();

        var request = Assert.Single(starter.Requests);
        Assert.Equal(Claude, request.FileName);
        Assert.Equal(Worktree, request.WorkingDirectory);
        Assert.Equal(
            [
                "-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--include-partial-messages", "--forward-subagent-text",
                "--session-id", U.ToString(), "--name", "20261210-demo-lead", "--mcp-config", McpConfigPath(U),
                "--settings", GuardSettingsPath(U),
                "--permission-prompt-tool", "mcp__sforge_app__approve", "--permission-mode", "acceptEdits",
            ],
            request.Arguments);
        Assert.DoesNotContain("--setting-sources", request.Arguments);
        Assert.DoesNotContain("--strict-mcp-config", request.Arguments);
    }

    [Fact]
    [Trait("AC", "chat-session.start-args")]
    public async Task ExtraArguments_FollowThePermissionMode()
    {
        var starter = new FakeInteractiveProcessStarter();
        var other = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var spec = ClaudeSessionSpec.New(other, Name, Worktree, Sforge, ["--model", "haiku"]) with { PermissionMode = PermissionMode.Auto };
        var (session, _) = Create(Launcher(starter), spec);

        await session.StartAsync();

        Assert.Equal([.. StandardArguments("--session-id", other, "auto"), "--model", "haiku"], starter.Requests.Single().Arguments);
    }

    [Fact]
    [Trait("AC", "chat-session.start-args")]
    public async Task ManualMode_IsPassedAsManual()
    {
        var starter = new FakeInteractiveProcessStarter();
        var (session, _) = Create(Launcher(starter), ClaudeSessionSpec.New(U, Name, Worktree, Sforge) with { PermissionMode = PermissionMode.Manual });

        await session.StartAsync();

        Assert.Equal(StandardArguments("--session-id", U, "manual"), starter.Requests.Single().Arguments);
    }

    [Fact]
    [Trait("AC", "chat-session.resume-args")]
    public async Task Resume_UsesResumeInPlaceOfSessionId_AndPassesTheMode()
    {
        var starter = new FakeInteractiveProcessStarter();
        var spec = ClaudeSessionSpec.ResumeOf(U, Name, Worktree, Sforge, 0.5m) with { PermissionMode = PermissionMode.Auto };
        var (session, _) = Create(Launcher(starter), spec);

        await session.StartAsync();

        var request = Assert.Single(starter.Requests);
        Assert.Equal(StandardArguments("--resume", U, "auto"), request.Arguments);
        Assert.Equal(Worktree, request.WorkingDirectory);
    }

    [Fact]
    [Trait("AC", "chat.resume-after-clear")]
    public async Task ResumeOfTheIdAfterClear_ResumesThatId_UnderTheAppsOwnSession()
    {
        const string afterClear = "0c2f4028-80db-493c-b3dd-51bcbd9b8abf";
        var starter = new FakeInteractiveProcessStarter();
        var (session, _) = Create(Launcher(starter), ClaudeSessionSpec.ResumeOf(U, Name, Worktree, Sforge, 0.5m) with { ResumeId = afterClear });

        await session.StartAsync();

        var expected = StandardArguments("--resume", U);
        expected[Array.IndexOf(expected, U.ToString())] = afterClear;
        Assert.Equal(expected, Assert.Single(starter.Requests).Arguments);
        Assert.Equal(U, session.SessionId);
    }

    [Fact]
    [Trait("AC", "chat-session.mcp-config")]
    public async Task Start_WritesTheMcpConfigOfThePermissionTool()
    {
        var expected = new JsonObject
        {
            ["mcpServers"] = new JsonObject
            {
                ["sforge_app"] = new JsonObject
                {
                    ["type"] = "stdio",
                    ["command"] = AppExe,
                    ["args"] = new JsonArray("--mcp-permission", "--pipe", Pipe, "--session", U.ToString()),
                },
            },
        };
        var (session, _) = Create(Launcher(new FakeInteractiveProcessStarter()), ClaudeSessionSpec.New(U, Name, Worktree, Sforge));

        await session.StartAsync();

        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(File.ReadAllText(McpConfigPath(U)))), File.ReadAllText(McpConfigPath(U)));
    }

    [Fact]
    [Trait("AC", "chat-session.mcp-config")]
    public async Task Start_ReplacesAnOldMcpConfig()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(McpConfigPath(U))!);
        File.WriteAllText(McpConfigPath(U), """{"mcpServers":{"other":{"type":"stdio","command":"x.exe"}}}""");
        var (session, _) = Create(Launcher(new FakeInteractiveProcessStarter()), ClaudeSessionSpec.ResumeOf(U, Name, Worktree, Sforge, null));

        await session.StartAsync();

        var config = JsonNode.Parse(File.ReadAllText(McpConfigPath(U)))!;
        var servers = config["mcpServers"]!.AsObject();
        Assert.Equal(["sforge_app"], servers.Select(p => p.Key));
        Assert.Equal(AppExe, (string?)servers["sforge_app"]!["command"]);
    }

    // The sforge guard as a PreToolUse hook (guard-settings.json of the guard-mechanism decision): one entry for Bash
    // and PowerShell that runs the session's sforge exe, quoted, with forward slashes so Claude Code's hook shell on
    // Windows runs it as the proven file did. Exit code 2 blocks the command when the guard itself cannot run, or does not end
    // within 10 s.
    private static JsonNode GuardSettings(string sforgeExe) => new JsonObject
    {
        ["hooks"] = new JsonObject
        {
            ["PreToolUse"] = new JsonArray(new JsonObject
            {
                ["matcher"] = "Bash|PowerShell",
                ["hooks"] = new JsonArray(new JsonObject
                {
                    ["type"] = "command",
                    ["command"] = $"/usr/bin/timeout 10 \"{sforgeExe.Replace('\\', '/')}\" hook claude pre-tool-use || exit 2",
                    ["timeout"] = 15,
                }),
            }),
        },
    };

    // The file that follows --settings in the arguments claude was started with.
    private static string SettingsFileOf(FakeInteractiveProcessStarter starter)
    {
        var arguments = Assert.Single(starter.Requests).Arguments.ToList();
        var at = arguments.IndexOf("--settings");
        Assert.True(at >= 0 && at + 1 < arguments.Count, "claude was started without --settings <file>: " + string.Join(' ', arguments));
        return arguments[at + 1];
    }

    [Theory]
    [Trait("AC", "guard.settings-hook")]
    [Trait("AC", "guard.fail-closed")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Start_PassesTheGuardHookOfTheSessionsSforgeExe(bool resume)
    {
        const string sforgeExe = @"C:\Program Files\sforge tools\sforge.exe";
        var starter = new FakeInteractiveProcessStarter();
        var spec = resume
            ? ClaudeSessionSpec.ResumeOf(U, Name, Worktree, sforgeExe, 0.5m, ["--setting-sources", "project"])
            : ClaudeSessionSpec.New(U, Name, Worktree, sforgeExe, ["--setting-sources", "project"]);
        var (session, _) = Create(Launcher(starter), spec);

        await session.StartAsync();

        var file = SettingsFileOf(starter);
        Assert.True(File.Exists(file), file);
        var text = File.ReadAllText(file);
        Assert.True(JsonNode.DeepEquals(GuardSettings(sforgeExe), JsonNode.Parse(text)), text);
    }

    [Fact]
    [Trait("AC", "guard.settings-hook")]
    [Trait("AC", "guard.fail-closed")]
    public async Task Start_PassesTheGuardHookInEveryPermissionMode()
    {
        foreach (var mode in Enum.GetValues<PermissionMode>())
        {
            var id = Guid.NewGuid();
            var starter = new FakeInteractiveProcessStarter();
            var (session, _) = Create(Launcher(starter), ClaudeSessionSpec.New(id, Name, Worktree, Sforge) with { PermissionMode = mode });

            await session.StartAsync();

            var text = File.ReadAllText(SettingsFileOf(starter));
            Assert.True(JsonNode.DeepEquals(GuardSettings(Sforge), JsonNode.Parse(text)), mode + ": " + text);
            await session.StopAsync();
        }
    }

    [Fact]
    [Trait("AC", "chat-session.env-host-removed")]
    public async Task Start_GivesClaudeTheCleanedEnvironment()
    {
        var starter = new FakeInteractiveProcessStarter();
        var (session, _) = Create(Launcher(starter), ClaudeSessionSpec.New(U, Name, Worktree, Sforge));

        await session.StartAsync();

        var expected = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["CLAUDE_CODE_GIT_BASH_PATH"] = @"C:\Git\bin\bash.exe",
        };
        foreach (var (name, value) in ClaudeProcessEnvironmentTests.Others)
        {
            expected[name] = value;
        }

        var actual = starter.Requests.Single().Environment;
        Assert.Equal(expected.Keys.Order(StringComparer.OrdinalIgnoreCase), actual.Keys.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in expected)
        {
            Assert.Equal(value, actual.Single(p => p.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value);
        }
    }

    [Fact]
    [Trait("AC", "chat-session.send")]
    public async Task Send_WritesOneStreamJsonUserLine()
    {
        var starter = new FakeInteractiveProcessStarter();
        var (session, _) = Create(Launcher(starter), ClaudeSessionSpec.New(U, Name, Worktree, Sforge));
        await session.StartAsync();

        await session.SendAsync("hello");

        var lines = starter.Last.StdinText.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        var line = Assert.Single(lines);
        var expected = JsonNode.Parse("""{"type":"user","message":{"role":"user","content":[{"type":"text","text":"hello"}]}}""");
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(line)), line);
    }

    [Fact]
    [Trait("AC", "chat-session.events")]
    public async Task RecordedTurn_RaisesTheEventsInOrder()
    {
        var starter = new FakeInteractiveProcessStarter();
        var (session, log) = Create(Launcher(starter), ClaudeSessionSpec.New(U, Name, Worktree, Sforge));
        await session.StartAsync();
        var claude = starter.Last;

        // One turn as experiment 2 recorded it (fields trimmed, paths replaced).
        claude.Emit("""{"type":"system","subtype":"init","cwd":"C:\\work\\repo","session_id":"e350fa78-393d-48a7-9663-b1041e57eb25","tools":["Bash","Read"],"mcp_servers":[{"name":"sforge_app","status":"connected"}],"model":"claude-opus-5-5","permissionMode":"default"}""");
        claude.Emit("""{"type":"stream_event","event":{"type":"message_start","message":{"model":"claude-opus-5-5","id":"msg_1","type":"message","role":"assistant","content":[]}},"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("""{"type":"stream_event","event":{"type":"content_block_start","index":0,"content_block":{"type":"tool_use","id":"toolu_1","name":"Bash","input":{}}},"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("""{"type":"stream_event","event":{"type":"content_block_delta","index":0,"delta":{"type":"input_json_delta","partial_json":"{\"command\": \"echo waited >"}},"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("""{"type":"assistant","message":{"model":"claude-opus-5-5","id":"msg_1","type":"message","role":"assistant","content":[{"type":"tool_use","id":"toolu_1","name":"Bash","input":{"command":"echo waited > exp2.txt","description":"Write text to exp2.txt"}}]},"parent_tool_use_id":null,"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("""{"type":"stream_event","event":{"type":"message_stop"},"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("""{"type":"rate_limit_event","rate_limit_info":{"status":"allowed","rateLimitType":"five_hour"},"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("""{"type":"user","message":{"role":"user","content":[{"tool_use_id":"toolu_1","type":"tool_result","content":"(Bash completed with no output)","is_error":false}]},"parent_tool_use_id":null,"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("""{"type":"system","subtype":"status","status":"requesting","session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("this line is not JSON");
        claude.Emit("""{"type":"stream_event","event":{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}},"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("""{"type":"stream_event","event":{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"done"}},"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("""{"type":"assistant","message":{"model":"claude-opus-5-5","id":"msg_2","type":"message","role":"assistant","content":[{"type":"text","text":"done"}]},"parent_tool_use_id":null,"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("""{"type":"stream_event","event":{"type":"content_block_stop","index":0},"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        claude.Emit("""{"type":"result","subtype":"success","is_error":false,"duration_ms":13000,"num_turns":2,"result":"done","stop_reason":"end_turn","session_id":"e350fa78-393d-48a7-9663-b1041e57eb25","total_cost_usd":0.0868532,"usage":{"input_tokens":4,"output_tokens":90}}""");
        claude.Exit(0);
        await log.WaitForAsync<SessionEnded>();

        var events = log.Events;
        Assert.Collection(
            events,
            e => Assert.Equal(new SessionStarted(U, false), e),
            e => Assert.Equal(new SessionInitialized(U, U.ToString(), "claude-opus-5-5"), e),
            e =>
            {
                var call = Assert.IsType<ToolCalled>(e);
                Assert.Equal(U, call.SessionId);
                Assert.Equal("toolu_1", call.ToolUseId);
                Assert.Equal("Bash", call.ToolName);
                Assert.Equal("echo waited > exp2.txt", call.Input.GetProperty("command").GetString());
            },
            e => Assert.Equal(new ToolResult(U, "toolu_1", "(Bash completed with no output)", false), e),
            e => Assert.Equal(new TextDelta(U, "done"), e),
            e => Assert.Equal(new AssistantText(U, "done"), e),
            e => Assert.Equal(new TurnCompleted(U, "success", false, "done", 0.0868532m, 0.0868532m), e),
            e => Assert.IsType<SessionEnded>(e));
    }

    [Fact]
    [Trait("AC", "chat-session.turn-cost")]
    public async Task NewSession_TurnCostIsTheDifferenceOfTotals()
    {
        var starter = new FakeInteractiveProcessStarter();
        var (session, log) = Create(Launcher(starter), ClaudeSessionSpec.New(U, Name, Worktree, Sforge));
        await session.StartAsync();

        starter.Last.Emit(Result(0.0868532m));
        starter.Last.Emit(Result(0.1m));
        var turns = await log.WaitForCountAsync<TurnCompleted>(2);

        Assert.Equal(0.0868532m, turns[0].TurnCostUsd);
        Assert.Equal(0.0868532m, turns[0].TotalCostUsd);
        Assert.Equal(0.0131468m, turns[1].TurnCostUsd);
        Assert.Equal(0.1m, turns[1].TotalCostUsd);
    }

    [Fact]
    [Trait("AC", "chat-session.turn-cost")]
    public async Task ResumedSession_SubtractsTheLastKnownTotal()
    {
        var starter = new FakeInteractiveProcessStarter();
        var (session, log) = Create(Launcher(starter), ClaudeSessionSpec.ResumeOf(U, Name, Worktree, Sforge, 0.00328817m));
        await session.StartAsync();

        starter.Last.Emit(Result(0.00355667m));
        var turn = (await log.WaitForCountAsync<TurnCompleted>(1))[0];

        Assert.Equal(0.0002685m, turn.TurnCostUsd);
        Assert.Equal(0.00355667m, turn.TotalCostUsd);
    }

    [Fact]
    [Trait("AC", "chat-session.turn-cost")]
    public async Task ResumedSession_WithUnknownTotal_FirstTurnCostIsUnknown()
    {
        var starter = new FakeInteractiveProcessStarter();
        var (session, log) = Create(Launcher(starter), ClaudeSessionSpec.ResumeOf(U, Name, Worktree, Sforge, null));
        await session.StartAsync();

        starter.Last.Emit(Result(0.00355667m));
        starter.Last.Emit(Result(0.00382556m));
        var turns = await log.WaitForCountAsync<TurnCompleted>(2);

        Assert.Null(turns[0].TurnCostUsd);
        Assert.Equal(0.00355667m, turns[0].TotalCostUsd);
        Assert.Equal(0.00026889m, turns[1].TurnCostUsd);
    }

    [Fact]
    [Trait("AC", "chat-session.stop")]
    public async Task Stop_ClosesStdin_AndClaudeExits()
    {
        var starter = new FakeInteractiveProcessStarter(exitOnStdinClose: true);
        var (session, log) = Create(Launcher(starter), ClaudeSessionSpec.New(U, Name, Worktree, Sforge));
        await session.StartAsync();

        await session.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(starter.Last.StdinClosed.Task.IsCompleted);
        Assert.False(starter.Last.Killed);
        var ended = await log.WaitForAsync<SessionEnded>();
        Assert.True(ended.Stopped);
        Assert.True(session.Completion.IsCompleted);
    }

    [Fact]
    [Trait("AC", "chat-session.stop")]
    public async Task Stop_KillsTheTreeWhenClaudeIgnoresStdinFor5Seconds()
    {
        var time = new FakeTimeProvider();
        var starter = new FakeInteractiveProcessStarter(exitOnStdinClose: false);
        var (session, log) = Create(Launcher(starter, time), ClaudeSessionSpec.New(U, Name, Worktree, Sforge));
        await session.StartAsync();
        var claude = starter.Last;

        var stop = session.StopAsync();
        await claude.StdinClosed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Let the session arm its 5 s wait (real time), then move the simulated clock.
        await Task.Delay(300);
        time.Advance(TimeSpan.FromSeconds(4.9));
        await Task.Delay(300);
        Assert.False(claude.Killed);

        time.Advance(TimeSpan.FromSeconds(0.1));
        await stop.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(claude.Killed);
        Assert.True((await log.WaitForAsync<SessionEnded>()).Stopped);
    }

    [Fact]
    [Trait("AC", "chat-session.stop")]
    public async Task ClaudeExitingOnItsOwn_ReportsExitCodeAndStderr()
    {
        var starter = new FakeInteractiveProcessStarter();
        var (session, log) = Create(Launcher(starter), ClaudeSessionSpec.New(U, Name, Worktree, Sforge));
        await session.StartAsync();

        starter.Last.EmitError("boom");
        starter.Last.Exit(1);
        var ended = await log.WaitForAsync<SessionEnded>();

        Assert.False(ended.Stopped);
        Assert.Equal(1, ended.ExitCode);
        Assert.Equal("boom", ended.StdErrTail.Trim());
    }

    [Fact]
    [Trait("AC", "chat-session.stop")]
    public async Task StopAll_StopsEveryRunningSession()
    {
        var starter = new FakeInteractiveProcessStarter(exitOnStdinClose: true);
        var launcher = Launcher(starter);
        var (first, firstLog) = Create(launcher, ClaudeSessionSpec.New(U, Name, Worktree, Sforge));
        var (second, secondLog) = Create(launcher, ClaudeSessionSpec.New(Guid.NewGuid(), "20261210-demo-reviewer", Worktree, Sforge));
        await first.StartAsync();
        await second.StartAsync();

        await launcher.StopAllAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.All(starter.Processes, p => Assert.True(p.StdinClosed.Task.IsCompleted));
        Assert.True((await firstLog.WaitForAsync<SessionEnded>()).Stopped);
        Assert.True((await secondLog.WaitForAsync<SessionEnded>()).Stopped);
    }
}
