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
    private readonly IEnvironmentSource _environment;

    public ClaudeTranscripts(IEnvironmentSource environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        _environment = environment;
    }

    public bool Exists(string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        var projects = ConfigDir() is { } config ? Path.Combine(config, "projects") : null;
        return projects is not null
            && Directory.Exists(projects)
            && Directory.EnumerateDirectories(projects).Any(project => File.Exists(Path.Combine(project, id + ".jsonl")));
    }

    private string? ConfigDir()
    {
        var variables = _environment.GetCurrent();
        if (variables.GetValueOrDefault("CLAUDE_CONFIG_DIR") is { Length: > 0 } config)
        {
            return config;
        }

        return variables.GetValueOrDefault("USERPROFILE") is { Length: > 0 } home ? Path.Combine(home, ".claude") : null;
    }
}
