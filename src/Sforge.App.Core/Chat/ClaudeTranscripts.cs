namespace Sforge.App.Core.Chat;

/// <summary>The transcripts Claude Code keeps; one it removed (cleanupPeriodDays) makes its chat read-only (readonly).</summary>
public interface IClaudeTranscripts
{
    /// <summary>True when Claude Code still has the transcript of the session id <paramref name="id"/>.</summary>
    bool Exists(string id);
}

/// <summary>
/// Looks for <c>&lt;claude config dir&gt;/projects/*/&lt;id&gt;.jsonl</c>; the config dir is <c>CLAUDE_CONFIG_DIR</c>, else
/// <c>%USERPROFILE%/.claude</c> (chat-design).
/// </summary>
public sealed class ClaudeTranscripts : IClaudeTranscripts
{
    public ClaudeTranscripts(IEnvironmentSource environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
    }

    public bool Exists(string id) => throw new NotImplementedException();
}
