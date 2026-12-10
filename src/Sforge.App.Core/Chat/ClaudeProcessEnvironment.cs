namespace Sforge.App.Core.Chat;

/// <summary>
/// The environment of a claude process the app starts: without the variables that a Claude Code session sets for its
/// own tools, so a session started from an app that was itself started inside Claude Code (<c>/sforge:app</c>) behaves
/// as one started from a plain terminal. A copy of sforge-cli's <c>RoleProcessEnvironment</c> rule (APP-22).
/// </summary>
public static class ClaudeProcessEnvironment
{
    /// <summary>
    /// Removes the host variables from <paramref name="environment"/> when it comes from inside Claude Code
    /// (a non-empty <c>CLAUDECODE</c>). A candidate is a name that starts with <c>CLAUDE</c> or is <c>AI_AGENT</c>.
    /// With <paramref name="persistentNames"/> (Windows: the registry's User and Machine variables) a candidate is
    /// kept only when that set names it; with null the fixed list of host variables is removed.
    /// </summary>
    public static void RemoveHostVariables(IDictionary<string, string?> environment, IReadOnlySet<string>? persistentNames) =>
        throw new NotImplementedException();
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
    public IReadOnlyDictionary<string, string?> GetCurrent() => throw new NotImplementedException();

    public IReadOnlySet<string>? GetPersistentNames() => throw new NotImplementedException();
}
