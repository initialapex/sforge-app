using Sforge.App.Core.Bridge;

namespace Sforge.App.Services;

/// <summary>The chat beside the workspace list, as other screens open it (chat-place, entry-points decisions).</summary>
public interface IChatPanel
{
    /// <summary>Shows the workspace's conversation beside the list, on the workspaces page, at <paramref name="focus"/>.</summary>
    void Show(string workspaceId, ChatFocus focus = ChatFocus.None);

    /// <summary>
    /// Shows the workspace's own conversation, where its lead starts (啟動 lead), also while another chat of the app is
    /// there, which <see cref="Show"/> would open.
    /// </summary>
    void ShowToStart(string workspaceId) => Show(workspaceId);

    /// <summary>
    /// Shows the session's conversation: a chat without a workspace yet; once it links, it goes on as its workspace's
    /// conversation. Only <see cref="ChatFocus.Composer"/> takes the keyboard to the chat (after-start).
    /// </summary>
    void ShowSession(Guid sessionId, ChatFocus focus = ChatFocus.None)
    {
    }

    /// <summary>
    /// Shows the read-only conversation of an agent of the workspace, or of the chat without one; without
    /// <paramref name="agentId"/> the lead's again.
    /// </summary>
    void ShowAgent(string? workspaceId, Guid? sessionId, string? agentId)
    {
    }

    /// <summary>
    /// Shows the conversation of the app's chat that visits the workspace, also while the workspace has one of its own; the
    /// right side stays with the visited workspace.
    /// </summary>
    void ShowVisitor(string workspaceId, Guid visitorId)
    {
    }

    /// <summary>The agent whose conversation is open in place of the lead's, by its id on the stage; null for the lead's.</summary>
    string? AgentId => null;

    event EventHandler? AgentChanged
    {
        add { }
        remove { }
    }
}

/// <summary>Whether the app can start an agent here: Claude Code was found by the environment check.</summary>
public interface IClaudeAvailability
{
    /// <summary>True when the last environment check found Claude Code.</summary>
    bool IsAvailable { get; }

    /// <summary>Raised when <see cref="IsAvailable"/> changed (another check, another repository).</summary>
    event EventHandler? Changed;
}

/// <summary>The developer's default browser.</summary>
public interface ILinkOpener
{
    /// <summary>Opens an http or https address; any other is refused and false.</summary>
    bool Open(string url);
}

/// <summary>The 對話 page as other screens use it (a row of a chat without a workspace).</summary>
public interface IChatsPage
{
    /// <summary>Shows the 對話 page with the session's conversation selected.</summary>
    void Show(Guid sessionId);
}
