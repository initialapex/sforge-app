using System.Text.Json;
using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Permissions;

/// <summary>How the permission card warns (APP-15): Risky is warning red with deny as the default button.</summary>
public enum PermissionRisk
{
    Normal,
    Risky,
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

    /// <summary>The rule claude keeps for the session with this allow; null for allow once and deny.</summary>
    public SessionRule? Rule { get; init; }

    public static PermissionAnswer Deny(string? reason) => new(false, reason);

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
    public static SessionRule? For(string toolName, JsonElement input, PermissionRisk risk) => throw new NotImplementedException();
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
