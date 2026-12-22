namespace Sforge.App.Core.Permissions;

/// <summary>
/// What became of one <c>open_task</c> call: the new lead's session and its repository, or <see cref="Error"/> with the
/// reason when nothing runs (tool-interface decision).
/// </summary>
public sealed record OpenTaskResult(Guid? SessionId, string? Repository, string? Error);

/// <summary>Opens a new task with a lead of its own for an agent of the app that asks for one (spawn-approach decision).</summary>
public interface ITaskOpener
{
    /// <summary>
    /// Starts a new task for <paramref name="request"/>, asked by the app's session <paramref name="caller"/>.
    /// <paramref name="repository"/> is a name or a path of the caller's repository or of one in its open group; null is the
    /// caller's own. It never throws for a refusal or a failed start: the result says why.
    /// </summary>
    Task<OpenTaskResult> OpenTaskAsync(Guid caller, string request, string? repository, CancellationToken cancellationToken = default);
}

/// <summary>The names of the <c>open_task</c> tool.</summary>
public static class OpenTaskTool
{
    public const string ToolName = "open_task";

    /// <summary>The name claude knows the tool by; the app allows it without asking (open-task-allowed decision).</summary>
    public const string ClaudeName = "mcp__sforge_app__open_task";
}
