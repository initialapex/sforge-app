using Sforge.App.Core.Bridge;

namespace Sforge.App.Services;

/// <summary>The chat panel as other screens use it (panel-scope and entry-points decisions).</summary>
public interface IChatPanel
{
    /// <summary>
    /// Shows the workspace's conversation without expanding a collapsed panel (its detail page opened). Another workspace
    /// than the shown one brings back what the panel's own button last set (chat-remember decision).
    /// </summary>
    void Follow(string workspaceId);

    /// <summary>Expands the panel and shows the workspace's conversation, at <paramref name="focus"/>.</summary>
    void Show(string workspaceId, ChatFocus focus = ChatFocus.None);

    /// <summary>
    /// Expands the panel at the workspace's own conversation, where its lead starts (啟動 lead), also while another chat
    /// of the app is there, which <see cref="Show"/> would open.
    /// </summary>
    void ShowToStart(string workspaceId) => Show(workspaceId);

    /// <summary>
    /// True while the panel is expanded; 放大畫面 of the 草圖 tab folds it and unfolds it again. A panel that cannot fold
    /// stays as it is. Nothing of this is remembered: only the panel's own button is.
    /// </summary>
    bool IsExpanded
    {
        get => true;
        set { }
    }

    /// <summary>
    /// Expands the panel and shows the session's conversation without taking the focus (after-send): a chat without a
    /// workspace yet; once it links, the panel goes on showing it as its workspace's conversation. A panel that shows
    /// workspaces only does nothing.
    /// </summary>
    void ShowSession(Guid sessionId)
    {
    }

    /// <summary>
    /// The question that the card of the shown detail page asks: the panel shows only a line for it (chat-one-question).
    /// Null while no such card shows.
    /// </summary>
    string? LeftRequestId
    {
        get => null;
        set { }
    }

    /// <summary>The developer pressed the line of <see cref="LeftRequestId"/>: the focus goes to its card.</summary>
    event EventHandler? LeftRequested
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
