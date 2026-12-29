namespace Sforge.App.Core.Chat;

/// <summary>
/// What a session to start or resume is: its id, its name (<c>&lt;workshop id&gt;-&lt;role&gt;</c>), the worktree it works in,
/// the sforge exe that judges its commands (<c>sforge guard</c>), whether it resumes, the session's last known total
/// cost (0 for a new session, null when a resumed session's total is unknown), and arguments added after the
/// standard ones (the live tests use them to keep the developer's Claude settings out).
/// </summary>
public sealed record ClaudeSessionSpec(
    Guid SessionId,
    string Name,
    string WorkingDirectory,
    string SforgeExe,
    bool Resume,
    decimal? LastTotalCostUsd,
    IReadOnlyList<string> ExtraArguments)
{
    /// <summary>
    /// The claude session id that <c>--resume</c> continues (resume-id-shape decision): after <c>/clear</c> claude goes on
    /// under a new id, while <see cref="SessionId"/> stays the app's key; null for a new session.
    /// </summary>
    public string? ResumeId { get; init; }

    /// <summary>
    /// The mode claude starts in (<c>--permission-mode</c>, auto-mode-headless); a new and a resumed session both take the
    /// current default (resume-mode), one that goes on after an idle stop its own last mode (keep-session-settings decision).
    /// </summary>
    public PermissionMode PermissionMode { get; init; } = PermissionMode.Auto;

    /// <summary>
    /// The model claude starts with (<c>--model</c>): an alias for a new session, the model it reported last for a resumed
    /// one (resume-argument); null passes none.
    /// </summary>
    public string? Model { get; init; }

    /// <summary>What the developer allowed for the rest of the session, for a claude that goes on after an idle stop (keep-session-settings decision).</summary>
    public IReadOnlyList<Permissions.SessionRule> AllowedRules { get; init; } = [];

    /// <summary>The copies of other repositories that claude may read but not write (reference-read-only decision).</summary>
    public IReadOnlyList<Groups.ReferenceCopy> References { get; init; } = [];

    /// <summary>A new session: nothing spent yet.</summary>
    public static ClaudeSessionSpec New(Guid sessionId, string name, string workingDirectory, string sforgeExe, IReadOnlyList<string>? extraArguments = null) =>
        new(sessionId, name, workingDirectory, sforgeExe, false, 0m, extraArguments ?? []);

    /// <summary>
    /// A session to continue with <c>--resume</c>; <paramref name="lastTotalCostUsd"/> is null when unknown, and
    /// <paramref name="resumeId"/> is the claude id to continue, the app's own id when null (current-id decision).
    /// </summary>
    public static ClaudeSessionSpec ResumeOf(Guid sessionId, string name, string workingDirectory, string sforgeExe, decimal? lastTotalCostUsd, IReadOnlyList<string>? extraArguments = null, string? resumeId = null) =>
        new(sessionId, name, workingDirectory, sforgeExe, true, lastTotalCostUsd, extraArguments ?? []) { ResumeId = resumeId ?? sessionId.ToString() };
}

/// <summary>
/// One headless claude session (APP-22). Subscribe to <see cref="EventReceived"/> before <see cref="StartAsync"/>;
/// events are raised on a background thread, in the order claude printed them.
/// </summary>
public interface IClaudeSession
{
    Guid SessionId { get; }

    event EventHandler<ChatEvent>? EventReceived;

    /// <summary>Completes after <see cref="SessionEnded"/> was raised.</summary>
    Task Completion { get; }

    /// <summary>Writes the MCP config, registers the session for permission prompts, and starts claude.</summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Sends one user message.</summary>
    Task SendAsync(string text, CancellationToken cancellationToken = default);

    /// <summary>Ends the running turn at once and keeps the process (interrupt-works); writes nothing when claude does not run.</summary>
    Task InterruptAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Switches the running claude to <paramref name="mode"/> without a restart (live-switch): one
    /// <c>set_permission_mode</c> control request. Completes when claude answers success, and raises
    /// <see cref="PermissionModeChanged"/>; throws <see cref="PermissionModeException"/> when claude answers with an
    /// error, does not answer within 10 s, or does not run (then nothing is written).
    /// </summary>
    Task SetPermissionModeAsync(PermissionMode mode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops one subagent at any depth or one background command by claude's task id, with one <c>stop_task</c> control
    /// request; the rest of the session goes on. Completes when claude answers success; throws
    /// <see cref="StopTaskException"/> when claude answers with an error, does not answer within 10 s, or does not run
    /// (then nothing is written).
    /// </summary>
    Task StopTaskAsync(string taskId, CancellationToken cancellationToken = default);

    /// <summary>Closes claude's stdin and, if it has not exited 5 s later, kills its process tree.</summary>
    Task StopAsync();
}
