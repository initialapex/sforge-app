namespace Sforge.App.Core.Chat;

/// <summary>
/// The background subagents that still run in a session the app did not start, read from its Claude Code transcript
/// (terminal-sessions and transcript-lines decisions).
/// </summary>
public interface IClaudeSubagents
{
    /// <summary>The running subagents of session <paramref name="sessionId"/>, oldest first; empty when none runs or the transcript is missing.</summary>
    IReadOnlyList<RunningSubagent> Running(string sessionId);
}

/// <summary>
/// Reads <c>&lt;claude config dir&gt;/projects/*/&lt;id&gt;.jsonl</c>: an async-launched Agent call starts a subagent, a
/// task-notification with its tool-use id ends it, and one whose own transcript
/// (<c>&lt;id&gt;/subagents/agent-&lt;agentId&gt;.jsonl</c>) has not changed for <see cref="StaleAfter"/> no longer counts.
/// Each read takes only the bytes added since the last one.
/// </summary>
public sealed class ClaudeSubagents : IClaudeSubagents
{
    /// <summary>A subagent whose transcript has not changed for this long is taken as gone with its killed session.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);

    private readonly IEnvironmentSource _environment;
    private readonly TimeProvider _time;

    public ClaudeSubagents(IEnvironmentSource environment, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(time);
        _environment = environment;
        _time = time;
    }

    public IReadOnlyList<RunningSubagent> Running(string sessionId) => throw new NotImplementedException();
}
