namespace Sforge.App.Core.Hub;

/// <summary>
/// Talks with the lead agent of a workspace (APP-16). A failure never throws: it reaches the hub as a failed session,
/// and the call returns false so the caller keeps the text (start-failure decision).
/// </summary>
public interface IConversations
{
    /// <summary>The sforge exe that judges the commands of the sessions started from now on.</summary>
    void Use(string sforgeExe);

    /// <summary>
    /// Sends the text to the workspace's session. Without one it starts a new session named <c>&lt;workspace&gt;-lead</c> in
    /// the workspace's worktree first; an ended one is resumed first, or started again when claude never answered.
    /// </summary>
    Task<bool> SendAsync(string workspaceId, string text, CancellationToken cancellationToken = default);

    /// <summary>Interrupts the running turn of the workspace's session; does nothing when no turn runs.</summary>
    Task StopTurnAsync(string workspaceId, CancellationToken cancellationToken = default);

    /// <summary>Interrupts every running turn and waits until each has ended, at most 5 s (close-while-running).</summary>
    Task StopAllTurnsAsync(CancellationToken cancellationToken = default);
}
