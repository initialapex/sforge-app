using System.Text.Json;
using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Permissions;

/// <summary>How the permission card warns (APP-15): Risky is warning red with deny as the default button.</summary>
public enum PermissionRisk
{
    Normal,
    Risky,

    /// <summary>guard does not check this tool (unchecked-tools): the card says so and has no default button.</summary>
    Unchecked,
}

/// <summary>One reason of <c>sforge guard</c> why a command needs the developer's confirmation.</summary>
public sealed record GuardFinding(string Rule, string Reason);

/// <summary>
/// claude asks whether a tool call may run. <paramref name="Findings"/> are guard's reasons (Bash and PowerShell
/// commands only); <paramref name="Note"/> says why guard could not check, when it could not.
/// </summary>
public sealed record PermissionAsked(
    Guid SessionId,
    string RequestId,
    string ToolName,
    string? ToolUseId,
    JsonElement Input,
    PermissionRisk Risk,
    IReadOnlyList<GuardFinding> Findings,
    string? Note) : ChatEvent(SessionId)
{
    /// <summary>
    /// The rule "allow for this session" would add (session-rule-scope), as the broker derived it with
    /// <see cref="SessionRules.For"/>; null when the prompt offers allow once only.
    /// </summary>
    public SessionRule? SessionRule { get; init; }

    /// <summary>The folder the session runs in: paths below it show relative (content-layout). Null when it is not known.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// The questions of an AskUserQuestion call, which the screens show as a question card instead of a permission
    /// card (ask-data-flow); null for every other tool and for an input without readable questions (ask-fallback).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<AskQuestion>? Questions => AskUserQuestion.Read(ToolName, Input);
}

/// <summary>A waiting permission request went away without an answer (claude cancelled the call or ended).</summary>
public sealed record PermissionWithdrawn(Guid SessionId, string RequestId) : ChatEvent(SessionId);

/// <summary>
/// The developer's answer: allow once, allow and add <see cref="Rule"/> for the rest of the session
/// (allow-for-session), or deny with the reason the agent reads.
/// </summary>
public sealed record PermissionAnswer(bool Allow, string? Message)
{
    public static PermissionAnswer AllowOnce { get; } = new(true, null);

    /// <summary>True when the app answered the prompt itself, not the developer (auto-answer-on-merge).</summary>
    public bool ByApp { get; init; }

    /// <summary>The rule claude keeps for the session with this allow; null for allow once and deny.</summary>
    public SessionRule? Rule { get; init; }

    public static PermissionAnswer Deny(string? reason) => new(false, reason);

    /// <summary>The answers of an AskUserQuestion call, question text to answer text; null for every other answer.</summary>
    public IReadOnlyDictionary<string, string>? Answers { get; init; }

    /// <summary>Answers an AskUserQuestion call: an allow that hands claude <paramref name="answers"/> (ask-answer-wire).</summary>
    public static PermissionAnswer Answered(IReadOnlyDictionary<string, string> answers) => new(true, null) { Answers = answers };

    /// <summary>Allows the call and adds <paramref name="rule"/> for the rest of the session.</summary>
    public static PermissionAnswer AllowForSession(SessionRule rule) => new(true, null) { Rule = rule };
}

/// <summary>
/// A rule claude keeps for the session (session-rule-wire): the tool and, for Bash, a prefix rule such as
/// <c>git commit *</c>; no <see cref="RuleContent"/> means the whole tool.
/// </summary>
public sealed record SessionRule(string ToolName, string? RuleContent)
{
    /// <summary>What the button and the conversation show: the rule content, or the tool's name for a whole tool.</summary>
    public string Text => RuleContent ?? ToolName;
}

/// <summary>The rule "allow for this session" offers for a request (session-rule-derive).</summary>
public static class SessionRules
{
    /// <summary>
    /// Bash: <c>&lt;first word&gt; *</c>, or <c>&lt;first two words&gt; *</c> for a tool with subcommands; none for a
    /// chained, substituted or assigning command. Other tools: the whole tool. PowerShell and Risky prompts: none (null).
    /// </summary>
    public static SessionRule? For(string toolName, JsonElement input, PermissionRisk risk)
    {
        if (risk == PermissionRisk.Risky || toolName == "PowerShell")
        {
            return null;
        }

        if (toolName != "Bash")
        {
            return new SessionRule(toolName, null);
        }

        return input.ValueKind == JsonValueKind.Object
            && input.TryGetProperty("command", out var command)
            && command.ValueKind == JsonValueKind.String
            && BashPrefix(command.GetString()!) is { } prefix
                ? new SessionRule(toolName, prefix + " *")
                : null;
    }

    // Tools whose first word alone is as wide as the tool: their rule takes the subcommand too.
    private static readonly HashSet<string> SubcommandTools = new(StringComparer.Ordinal)
    {
        "git", "dotnet", "npm", "pnpm", "yarn", "gh", "glab", "docker", "cargo", "go", "pip", "conda", "winget", "kubectl", "sforge",
    };

    // claude checks each part of a chained command on its own, so a rule from the first part would not stop the next ask.
    private static readonly string[] ChainMarks = ["&&", "||", ";", "|", "\n", "\r", "`", "$("];

    // The words a prefix rule of the command starts with; null when no rule fits it.
    private static string? BashPrefix(string command)
    {
        var trimmed = command.Trim();
        if (trimmed.Length == 0 || ChainMarks.Any(m => trimmed.Contains(m, StringComparison.Ordinal)))
        {
            return null;
        }

        var words = trimmed.Split([' ', '\t'], 3, StringSplitOptions.RemoveEmptyEntries);
        var first = words[0];

        // A variable assignment (NAME=...) changes what the command runs.
        var equals = first.IndexOf('=', StringComparison.Ordinal);
        if (equals > 0 && first[..equals].All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            return null;
        }

        if (!SubcommandTools.Contains(first))
        {
            return first;
        }

        return words.Length >= 2 && !words[1].StartsWith('-') ? first + " " + words[1] : null;
    }
}

/// <summary>The permission prompts of the app's sessions as they arrive and go, and the way to answer them.</summary>
public interface IPermissionEvents
{
    event EventHandler<PermissionAsked>? PermissionAsked;

    event EventHandler<PermissionWithdrawn>? PermissionWithdrawn;

    /// <summary>Answers a waiting request; false when it is unknown, already answered, or withdrawn.</summary>
    bool Answer(string requestId, PermissionAnswer answer);
}

/// <summary>Sessions whose permission prompts the app answers, and the pipe their permission tool connects to.</summary>
public interface IPermissionRegistry
{
    string PipeName { get; }

    /// <summary>Prompts of <paramref name="sessionId"/> are judged by <paramref name="sforgeExe"/> in <paramref name="workingDirectory"/>.</summary>
    void Register(Guid sessionId, string workingDirectory, string sforgeExe);

    void Unregister(Guid sessionId);
}
