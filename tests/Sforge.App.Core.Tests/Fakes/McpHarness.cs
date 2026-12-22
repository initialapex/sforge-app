using System.IO.Pipelines;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>
/// The permission tool's MCP server and an MCP client from the official SDK, joined by in-memory streams: the test
/// plays claude and speaks the real MCP protocol (tool calls, progress notifications, cancellation).
/// </summary>
public sealed class McpHarness : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly McpServer _server;
    private readonly Task _serverRun;
    private readonly McpClient _client;

    private McpHarness(McpServer server, Task serverRun, McpClient client)
    {
        _server = server;
        _serverRun = serverRun;
        _client = client;
    }

    public static async Task<McpHarness> StartAsync(PermissionTool tool)
    {
        var toServer = new Pipe();
        var toClient = new Pipe();
        var server = PermissionMcpServer.Create(tool, new StreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream()));
        var harness = default(McpHarness);
        var stop = new CancellationTokenSource();
        var run = server.RunAsync(stop.Token);
        var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()));
        harness = new McpHarness(server, run, client);
        harness._stop.Token.Register(stop.Cancel);
        return harness;
    }

    /// <summary>Calls <c>approve</c> as claude does and returns the text of the result.</summary>
    public async Task<string> ApproveAsync(
        string toolName,
        string inputJson,
        string? toolUseId,
        IProgress<ProgressNotificationValue>? progress = null,
        CancellationToken cancellationToken = default)
    {
        using var input = JsonDocument.Parse(inputJson);
        var arguments = new Dictionary<string, object?>
        {
            ["tool_name"] = toolName,
            ["input"] = input.RootElement.Clone(),
            ["tool_use_id"] = toolUseId,
        };
        var result = await _client.CallToolAsync(PermissionTool.ToolName, arguments, progress, cancellationToken: cancellationToken);
        return string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text));
    }

    /// <summary>The names of the tools the server offers.</summary>
    public async Task<IReadOnlyList<string>> ToolNamesAsync() => [.. (await _client.ListToolsAsync()).Select(t => t.Name)];

    /// <summary>Calls <c>open_task</c> as claude does and returns the JSON of the result.</summary>
    public async Task<JsonElement> OpenTaskAsync(string request, string? repository = null)
    {
        var arguments = new Dictionary<string, object?> { ["request"] = request };
        if (repository is not null)
        {
            arguments["repository"] = repository;
        }

        var result = await _client.CallToolAsync("open_task", arguments);
        var text = string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text));
        using var json = JsonDocument.Parse(text);
        return json.RootElement.Clone();
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _stop.CancelAsync();
        try
        {
            await _serverRun.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (OperationCanceledException)
        {
        }
        catch (TimeoutException)
        {
        }

        await _server.DisposeAsync();
        _stop.Dispose();
    }
}

/// <summary>Collects progress notifications as the client receives them.</summary>
public sealed class ProgressLog : IProgress<ProgressNotificationValue>
{
    private readonly List<ProgressNotificationValue> _values = [];

    public IReadOnlyList<ProgressNotificationValue> Values
    {
        get
        {
            lock (_values)
            {
                return [.. _values];
            }
        }
    }

    public void Report(ProgressNotificationValue value)
    {
        lock (_values)
        {
            _values.Add(value);
        }
    }
}
