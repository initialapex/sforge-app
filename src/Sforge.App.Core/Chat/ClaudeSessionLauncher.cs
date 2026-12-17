using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Chat;

/// <summary>
/// Fixed facts of the app for every session: the claude exe to start, this app's exe (the permission tool runs it
/// with <c>--mcp-permission</c>), and the app's data folder (the MCP configs go to <c>&lt;DataRoot&gt;\sessions\&lt;id&gt;\mcp.json</c>).
/// </summary>
public sealed record ClaudeLaunchSettings(string ClaudeExe, string AppExe, string DataRoot);

/// <summary>
/// Creates the app's claude sessions (APP-22) and stops them all when the app exits. Each session is one
/// <c>claude -p</c> process in stream-json mode in its worktree, with an app-made MCP config whose
/// <c>sforge_app</c> server is this app's permission tool.
/// </summary>
public sealed class ClaudeSessionLauncher(
    ClaudeLaunchSettings settings,
    IInteractiveProcessStarter starter,
    IEnvironmentSource environment,
    IPermissionRegistry permissions,
    TimeProvider time)
{
    /// <summary>The MCP tool claude asks for permission (<c>--permission-prompt-tool</c>).</summary>
    public const string PermissionPromptTool = "mcp__sforge_app__approve";

    private readonly List<ClaudeSession> _sessions = [];

    /// <summary>A session, not started yet: subscribe to its events, then start it.</summary>
    public IClaudeSession Create(ClaudeSessionSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var session = new ClaudeSession(spec, settings, starter, environment, permissions, time);
        lock (_sessions)
        {
            _sessions.Add(session);
        }

        // An ended session needs no stop at the app's exit.
        _ = session.Completion.ContinueWith(
            _ =>
            {
                lock (_sessions)
                {
                    _sessions.Remove(session);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return session;
    }

    /// <summary>Stops every session this launcher created that is still running (the app's exit).</summary>
    public Task StopAllAsync()
    {
        List<ClaudeSession> sessions;
        lock (_sessions)
        {
            sessions = [.. _sessions];
        }

        return Task.WhenAll(sessions.Select(s => s.StopAsync()));
    }
}
