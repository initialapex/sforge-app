using System.Collections;

namespace Sforge.App.Core.Chat;

/// <summary>
/// The environment of a claude process the app starts: without the variables that a Claude Code session sets for its
/// own tools, so a session started from an app that was itself started inside Claude Code (<c>/sforge:app</c>) behaves
/// as one started from a plain terminal. A copy of sforge-cli's <c>RoleProcessEnvironment</c> rule (APP-22).
/// </summary>
public static class ClaudeProcessEnvironment
{
    private static readonly string[] FixedNames =
    [
        "CLAUDECODE", "CLAUDE_PID", "CLAUDE_EFFORT", "CLAUDE_JOB_DIR", "AI_AGENT", "CLAUDE_AGENT_SDK_VERSION",
        "CLAUDE_CODE_ENTRYPOINT", "CLAUDE_CODE_TERMINAL_MCP_TOOLS", "CLAUDE_CODE_ACCOUNT_UUID",
        "CLAUDE_CODE_ORGANIZATION_UUID", "CLAUDE_CODE_USER_EMAIL",
    ];

    private static readonly string[] FixedPrefixes =
    [
        "CLAUDE_CODE_HOST_", "CLAUDE_CODE_SESSION_", "CLAUDE_CODE_CHILD_", "CLAUDE_CODE_MESSAGING_",
        "CLAUDE_CODE_SDK_", "CLAUDE_CODE_DESKTOP_",
    ];

    /// <summary>
    /// Removes the host variables from <paramref name="environment"/> when it comes from inside Claude Code
    /// (a non-empty <c>CLAUDECODE</c>). A candidate is a name that starts with <c>CLAUDE</c> or is <c>AI_AGENT</c>.
    /// With <paramref name="persistentNames"/> (Windows: the registry's User and Machine variables) a candidate is
    /// kept only when that set names it; with null the fixed list of host variables is removed.
    /// </summary>
    public static void RemoveHostVariables(IDictionary<string, string?> environment, IReadOnlySet<string>? persistentNames)
    {
        ArgumentNullException.ThrowIfNull(environment);

        // The dictionary may compare ordinally, so look CLAUDECODE up by any casing.
        if (!environment.Any(p => p.Key.Equals("CLAUDECODE", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(p.Value)))
        {
            return;
        }

        // The given set's comparer may be ordinal; names compare case-insensitively.
        var persistent = persistentNames is null ? null : new HashSet<string>(persistentNames, StringComparer.OrdinalIgnoreCase);
        var remove = environment.Keys
            .Where(IsCandidate)
            .Where(name => persistent is null ? IsFixedHostName(name) : !persistent.Contains(name))
            .ToList();
        foreach (var name in remove)
        {
            environment.Remove(name);
        }
    }

    private static bool IsCandidate(string name) =>
        name.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase) || name.Equals("AI_AGENT", StringComparison.OrdinalIgnoreCase);

    private static bool IsFixedHostName(string name) =>
        FixedNames.Contains(name, StringComparer.OrdinalIgnoreCase)
        || FixedPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Where the environment of a started program comes from; tests replace it.</summary>
public interface IEnvironmentSource
{
    /// <summary>This process's environment variables.</summary>
    IReadOnlyDictionary<string, string?> GetCurrent();

    /// <summary>The names in the registry's User and Machine environment; null when they cannot be read.</summary>
    IReadOnlySet<string>? GetPersistentNames();
}

/// <summary>The real process environment and the Windows registry.</summary>
public sealed class SystemEnvironmentSource : IEnvironmentSource
{
    public IReadOnlyDictionary<string, string?> GetCurrent()
    {
        var current = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            current[(string)entry.Key] = entry.Value as string;
        }

        return current;
    }

    public IReadOnlySet<string>? GetPersistentNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in new[] { EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
        {
            foreach (var name in Environment.GetEnvironmentVariables(target).Keys.Cast<string>())
            {
                names.Add(name);
            }
        }

        return names;
    }
}
