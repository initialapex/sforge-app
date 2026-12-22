using System.ComponentModel;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Sforge.App.Core.Permissions;

/// <summary>
/// The app's MCP tools for its claude sessions. Permission prompts: the <c>approve</c> tool that claude calls (<c>--permission-prompt-tool
/// mcp__sforge_app__approve</c>). It passes the request to the running app over the pipe and returns the answer as
/// claude expects it: <c>{"behavior":"allow","updatedInput":...}</c> or <c>{"behavior":"deny","message":...}</c>.
/// While it waits it sends a progress notification every <see cref="ProgressInterval"/>, because claude gives up on a
/// tool call that sends nothing for 30 minutes (experiment 2, PR #2). The <c>open_task</c> tool asks the app over the same
/// pipe for a new task (tool-interface decision).
/// </summary>
public sealed class PermissionTool(string pipeName, Guid sessionId, TimeProvider time)
{
    public const string ToolName = "approve";

    public const string UnreachableMessage = "sforge-app is not running, so the developer cannot be asked.";

    public const string OpenTaskUnreachableMessage = "sforge-app is not running, so it cannot open the task.";

    public const string DeniedWithoutReason = "The developer denied this tool call.";

    public static readonly TimeSpan ProgressInterval = TimeSpan.FromSeconds(60);

    // A running app accepts at once; a missing pipe must not keep claude waiting (app-unreachable: within 5 s).
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(2);

    public string PipeName { get; } = pipeName;

    public Guid SessionId { get; } = sessionId;

    /// <summary>Asks the app whether <paramref name="toolName"/> may run with <paramref name="input"/>; returns claude's answer JSON.</summary>
    internal async Task<string> ApproveAsync(
        string toolName, JsonElement input, string? toolUseId, IProgress<ProgressNotificationValue> progress, CancellationToken cancellationToken)
    {
        var reply = await WithProgressAsync(
            "Waiting for the developer's answer in sforge-app.",
            progress,
            () => AskAppAsync(new PermissionWire.Request(SessionId, toolName, toolUseId, input), PermissionWire.ReadReply, cancellationToken)).ConfigureAwait(false);
        return reply switch
        {
            null => Deny(UnreachableMessage),
            { Allow: true, Answers: { } answers } => AllowWithAnswers(input, answers),
            { Allow: true, Rule: { } rule } => AllowForSession(input, rule),
            { Allow: true } => JsonSerializer.Serialize(new { behavior = "allow", updatedInput = input }),
            _ => Deny(string.IsNullOrWhiteSpace(reply.Message) ? DeniedWithoutReason : reply.Message),
        };
    }

    /// <summary>Asks the app to open a new task; returns the JSON that claude reads: the new session, or why there is none.</summary>
    internal async Task<string> OpenTaskAsync(
        string request, string? repository, IProgress<ProgressNotificationValue> progress, CancellationToken cancellationToken)
    {
        // The start waits for the copies of the group's repositories, which can take over a minute.
        var result = await WithProgressAsync(
            "Waiting for sforge-app to start the task's lead.",
            progress,
            () => AskAppAsync(new PermissionWire.OpenTaskRequest(SessionId, request, repository), PermissionWire.ReadOpenTaskResult, cancellationToken)).ConfigureAwait(false);
        return result?.SessionId is { } session
            ? JsonSerializer.Serialize(new { opened = true, session, repository = result.Repository })
            : JsonSerializer.Serialize(new { opened = false, error = result is null ? OpenTaskUnreachableMessage : result.Error });
    }

    // Runs one call to the app; claude gets a progress notification every ProgressInterval until it ends.
    private async Task<T> WithProgressAsync<T>(string message, IProgress<ProgressNotificationValue> progress, Func<Task<T>> call)
    {
        // The timer runs before the request leaves, so no wait of any length goes without progress.
        var ticks = 0;
        var timer = time.CreateTimer(
            _ => progress.Report(new ProgressNotificationValue
            {
                Progress = Interlocked.Increment(ref ticks),
                Message = message,
            }),
            null,
            ProgressInterval,
            ProgressInterval);
        try
        {
            return await call().ConfigureAwait(false);
        }
        finally
        {
            // Answered, cancelled or unreachable: no more progress either way.
            await timer.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static string Deny(string message) => JsonSerializer.Serialize(new { behavior = "deny", message });

    // ask-answer-wire: AskUserQuestion reads its answers from updatedInput.answers, question text to answer text.
    private static string AllowWithAnswers(JsonElement input, IReadOnlyDictionary<string, string> answers)
    {
        var updated = JsonSerializer.SerializeToNode(input) as JsonObject ?? [];
        var answersJson = new JsonObject();
        foreach (var (question, answer) in answers)
        {
            answersJson[question] = answer;
        }

        updated["answers"] = answersJson;
        return new JsonObject { ["behavior"] = "allow", ["updatedInput"] = updated }.ToJsonString();
    }

    // session-rule-wire: claude keeps the rule for the session; a rule without content is the whole tool.
    private static string AllowForSession(JsonElement input, SessionRule rule)
    {
        var ruleJson = new JsonObject { ["toolName"] = rule.ToolName };
        if (rule.RuleContent is { } content)
        {
            ruleJson["ruleContent"] = content;
        }

        return new JsonObject
        {
            ["behavior"] = "allow",
            ["updatedInput"] = JsonSerializer.SerializeToNode(input),
            ["updatedPermissions"] = new JsonArray(new JsonObject
            {
                ["type"] = "addRules",
                ["behavior"] = "allow",
                ["destination"] = "session",
                ["rules"] = new JsonArray(ruleJson),
            }),
        }.ToJsonString();
    }

    // The app's reply, or null when the app cannot be reached or hung up without one.
    private async Task<TReply?> AskAppAsync<TRequest, TReply>(TRequest request, Func<string?, TReply?> read, CancellationToken cancellationToken)
        where TReply : class
    {
        // Disposing the pipe on cancellation is how the broker learns that the request was withdrawn.
        await using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            await pipe.ConnectAsync((int)ConnectTimeout.TotalMilliseconds, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return null;
        }

        try
        {
            using var reader = new StreamReader(pipe, PermissionWire.Encoding, false, 4096, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, PermissionWire.Encoding, 4096, leaveOpen: true);
            await PermissionWire.WriteAsync(writer, request, cancellationToken).ConfigureAwait(false);
            return read(await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (IOException)
        {
            // The app went away while it was asked.
            return null;
        }
    }

    /// <summary>The tools as the MCP SDK serves them; the parameter names are the ones claude sends.</summary>
    internal IReadOnlyList<McpServerTool> CreateServerTools() => [CreateApproveTool(), CreateOpenTaskTool()];

    private McpServerTool CreateApproveTool() =>
        McpServerTool.Create(
            (string tool_name, JsonElement input, IProgress<ProgressNotificationValue> progress, CancellationToken cancellationToken, string? tool_use_id = null) =>
                ApproveAsync(tool_name, input, tool_use_id, progress, cancellationToken),
            new McpServerToolCreateOptions
            {
                Name = ToolName,
                Description = "Asks the developer in sforge-app whether a tool call may run.",
            });

    private McpServerTool CreateOpenTaskTool() =>
        McpServerTool.Create(
            ([Description("The full, self-contained request of the task. The new lead sees nothing of this conversation.")] string request,
                IProgress<ProgressNotificationValue> progress,
                CancellationToken cancellationToken,
                [Description("Name or path of the repository to open the task in: this one or another one of the open group. Omit it for this repository.")] string? repository = null) =>
                OpenTaskAsync(request, repository, progress, cancellationToken),
            new McpServerToolCreateOptions
            {
                Name = OpenTaskTool.ToolName,
                Description = """
                    Opens a new task as its own workshop with its own lead in sforge-app. One call opens one task.
                    Use it instead of starting tasks with subagents or `sforge start` when several tasks are wanted, also for another repository of the open group.
                    List the split and let the developer confirm it first: the task starts at once, without another question.
                    Returns {"opened":true,"session":"<id>","repository":"<path>"}, or {"opened":false,"error":"<reason>"}; one call that fails does not affect the others.
                    """,
            });
}

/// <summary>The stdio MCP server of <c>sforge-app.exe --mcp-permission --pipe &lt;name&gt; --session &lt;id&gt;</c>.</summary>
public static class PermissionMcpServer
{
    /// <summary>The argument that switches sforge-app.exe into the permission tool instead of the window.</summary>
    public const string ModeArgument = "--mcp-permission";

    /// <summary>The name claude knows the server by: its tools are <c>mcp__sforge_app__approve</c> and <see cref="OpenTaskTool.ClaudeName"/>.</summary>
    private const string ServerName = "sforge_app";

    /// <summary>An MCP server with the tools of <paramref name="tool"/> on <paramref name="transport"/>; call its RunAsync.</summary>
    public static McpServer Create(PermissionTool tool, ITransport transport)
    {
        ArgumentNullException.ThrowIfNull(tool);
        var options = new McpServerOptions
        {
            ServerInfo = ServerInfo(),
            ToolCollection = [.. tool.CreateServerTools()],
        };
        return McpServer.Create(transport, options);
    }

    /// <summary>Runs the server on stdin and stdout until claude closes them; returns the exit code (2 for bad arguments).</summary>
    public static async Task<int> RunAsync(IReadOnlyList<string> args, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        var pipe = ValueOf(args, "--pipe");
        if (string.IsNullOrWhiteSpace(pipe) || !Guid.TryParse(ValueOf(args, "--session"), out var session))
        {
            await Console.Error.WriteLineAsync($"usage: sforge-app.exe {ModeArgument} --pipe <name> --session <id>").ConfigureAwait(false);
            return 2;
        }

        var tool = new PermissionTool(pipe, session, TimeProvider.System);

        // An empty builder: no appsettings.json from claude's working folder, no environment configuration.
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());

        // stdout is the MCP channel: logs go to stderr only.
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace).SetMinimumLevel(LogLevel.Warning);
        builder.Services
            .AddMcpServer(o => o.ServerInfo = ServerInfo())
            .WithStdioServerTransport()
            .WithTools(tool.CreateServerTools());
        using var host = builder.Build();
        await host.RunAsync(cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private static Implementation ServerInfo() => new()
    {
        Name = ServerName,
        Version = typeof(PermissionMcpServer).Assembly.GetName().Version?.ToString() ?? "0.0.0",
    };

    private static string? ValueOf(IReadOnlyList<string> args, string option)
    {
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (string.Equals(args[i], option, StringComparison.Ordinal))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
