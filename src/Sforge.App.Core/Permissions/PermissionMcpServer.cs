using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Sforge.App.Core.Permissions;

/// <summary>
/// The MCP end of permission prompts: the <c>approve</c> tool that claude calls (<c>--permission-prompt-tool
/// mcp__sforge_app__approve</c>). It passes the request to the running app over the pipe and returns the answer as
/// claude expects it: <c>{"behavior":"allow","updatedInput":...}</c> or <c>{"behavior":"deny","message":...}</c>.
/// While it waits it sends a progress notification every <see cref="ProgressInterval"/>, because claude gives up on a
/// tool call that sends nothing for 30 minutes (experiment 2, PR #2).
/// </summary>
public sealed class PermissionTool(string pipeName, Guid sessionId, TimeProvider time)
{
    public const string ToolName = "approve";

    public const string UnreachableMessage = "sforge-app is not running, so the developer cannot be asked.";

    public const string DeniedWithoutReason = "The developer denied this tool call.";

    public static readonly TimeSpan ProgressInterval = TimeSpan.FromSeconds(60);

    public string PipeName { get; } = pipeName;

    public Guid SessionId { get; } = sessionId;

    internal TimeProvider Time => time;
}

/// <summary>The stdio MCP server of <c>sforge-app.exe --mcp-permission --pipe &lt;name&gt; --session &lt;id&gt;</c>.</summary>
public static class PermissionMcpServer
{
    /// <summary>The argument that switches sforge-app.exe into the permission tool instead of the window.</summary>
    public const string ModeArgument = "--mcp-permission";

    /// <summary>An MCP server with the <c>approve</c> tool on <paramref name="transport"/>; call its RunAsync.</summary>
    public static McpServer Create(PermissionTool tool, ITransport transport) => throw new NotImplementedException();

    /// <summary>Runs the server on stdin and stdout until claude closes them; returns the exit code (2 for bad arguments).</summary>
    public static Task<int> RunAsync(IReadOnlyList<string> args, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
