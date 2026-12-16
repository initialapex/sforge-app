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

    /// <summary>
    /// Starts a new chat (chat-design): a new session id, named <c>chat-&lt;yyyyMMdd-HHmmss&gt;</c>, in the repository's root,
    /// with <paramref name="text"/> as its first message. Never waits for another chat (parallel-chats). Returns the new
    /// session id, or null when it could not start.
    /// </summary>
    Task<Guid?> StartChatAsync(string text, CancellationToken cancellationToken = default);

    /// <summary>Sends the text to the session; an ended one is resumed first, in the session's own working directory.</summary>
    Task<bool> SendToSessionAsync(Guid sessionId, string text, CancellationToken cancellationToken = default);

    /// <summary>Interrupts the running turn of the session; does nothing when no turn runs.</summary>
    Task StopSessionTurnAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a chat: a running turn is stopped first; a chat without a workspace leaves the hub and its history
    /// (<see cref="ChatDeleted"/>), a linked one only leaves the chat list (<see cref="ChatHidden"/>).
    /// </summary>
    Task DeleteChatAsync(Guid sessionId, CancellationToken cancellationToken = default);
}
