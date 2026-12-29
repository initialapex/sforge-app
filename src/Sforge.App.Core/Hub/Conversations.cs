using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Hub;

/// <summary>
/// Talks with the lead agent of a workspace (APP-16). A failure never throws: it reaches the hub as a failed session,
/// and the call returns false so the caller keeps the text (start-failure decision).
/// </summary>
public interface IConversations
{
    /// <summary>
    /// The sforge exe that judges the commands of the sessions started from now on; one that is gone at a start is
    /// looked for again, and without any no session starts (guard-find-or-refuse).
    /// </summary>
    void Use(string sforgeExe);

    /// <summary>
    /// The same for the sessions of <paramref name="repository"/>, also of those that start after the app switched to
    /// another one; one that knows a single exe ignores it.
    /// </summary>
    void Use(string sforgeExe, string repository) => Use(sforgeExe);

    /// <summary>
    /// Sends the text to the workspace's session. Without one it starts a new session named <c>&lt;workspace&gt;-lead</c> in
    /// the workspace's worktree first; an ended one is resumed first, or started again when claude never answered.
    /// </summary>
    Task<bool> SendAsync(string workspaceId, string text, CancellationToken cancellationToken = default);

    /// <summary>
    /// The same to the workspace of <paramref name="repository"/> (null: the current one): another one of the group may have
    /// a workspace of the same id. One that knows a single repository ignores it.
    /// </summary>
    Task<bool> SendAsync(string? repository, string workspaceId, string text, CancellationToken cancellationToken = default) =>
        SendAsync(workspaceId, text, cancellationToken);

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

    /// <summary>
    /// Starts a chat that opens a new task (force-task, pending-model): <see cref="StartChatAsync"/> with
    /// <see cref="NewTaskPrompt.Compose"/> of <paramref name="request"/> as its first message, marked
    /// <see cref="AgentSessionInfo.IsNewTask"/>. Returns the new session id, or null when it could not start; one that
    /// cannot start new tasks always answers null.
    /// </summary>
    Task<Guid?> StartNewTaskAsync(string request, CancellationToken cancellationToken = default) =>
        Task.FromResult<Guid?>(null);

    /// <summary>
    /// The same in <paramref name="repository"/> (null: the current one), also while another one is open (new-task-repo).
    /// One that knows a single repository ignores it.
    /// </summary>
    Task<Guid?> StartNewTaskAsync(string? repository, string request, CancellationToken cancellationToken = default) =>
        StartNewTaskAsync(request, cancellationToken);

    /// <summary>
    /// Starts a chat that opens a new task for issue <paramref name="number"/> (start-from-issue): like
    /// <see cref="StartNewTaskAsync"/>, with <see cref="NewTaskPrompt.ComposeForIssue"/> as its first message. Returns the
    /// new session id, or null when it could not start; one that cannot start new tasks always answers null.
    /// </summary>
    Task<Guid?> StartIssueTaskAsync(int number, string title, CancellationToken cancellationToken = default) =>
        Task.FromResult<Guid?>(null);

    /// <summary>
    /// The same in <paramref name="repository"/> (null: the current one), the one whose tracker has the issue. One that
    /// knows a single repository ignores it.
    /// </summary>
    Task<Guid?> StartIssueTaskAsync(string? repository, int number, string title, CancellationToken cancellationToken = default) =>
        StartIssueTaskAsync(number, title, cancellationToken);

    /// <summary>Sends the text to the session; an ended one is resumed first, in the session's own working directory.</summary>
    Task<bool> SendToSessionAsync(Guid sessionId, string text, CancellationToken cancellationToken = default);

    /// <summary>Interrupts the running turn of the session; does nothing when no turn runs.</summary>
    Task StopSessionTurnAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a chat: a running turn is stopped first; a chat without a workspace leaves the hub and its history
    /// (<see cref="ChatDeleted"/>), a linked one only leaves the chat list (<see cref="ChatHidden"/>).
    /// </summary>
    Task DeleteChatAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The mode new sessions start in, and resumed ones too (default-source, resume-mode), except one that the app stopped
    /// because it was idle, which keeps its own (keep-session-settings): the one last picked in a chat, auto before any pick.
    /// </summary>
    PermissionMode DefaultPermissionMode { get; }

    /// <summary>Makes <paramref name="mode"/> the default for the sessions started from now on and saves it in the app's settings.</summary>
    void SaveDefaultPermissionMode(PermissionMode mode);

    /// <summary>The mode the session's claude runs in now, or goes on in after an idle stop; null when no claude of the app runs for it otherwise.</summary>
    PermissionMode? PermissionModeOf(Guid sessionId);

    /// <summary>
    /// Switches the running claude of the session to <paramref name="mode"/> without a restart (live-switch); throws
    /// <see cref="PermissionModeException"/> when claude refuses, does not answer within 10 s, or does not run. After an idle
    /// stop it is the mode the next message goes on in (keep-session-settings).
    /// </summary>
    Task SetPermissionModeAsync(Guid sessionId, PermissionMode mode, CancellationToken cancellationToken = default);
}
