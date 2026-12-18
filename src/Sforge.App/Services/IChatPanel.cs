using Sforge.App.Core.Bridge;

namespace Sforge.App.Services;

/// <summary>The chat panel as other screens use it (panel-scope and entry-points decisions).</summary>
public interface IChatPanel
{
    /// <summary>Shows the workspace's conversation without expanding a collapsed panel (its detail page opened).</summary>
    void Follow(string workspaceId);

    /// <summary>Expands the panel and shows the workspace's conversation, at <paramref name="focus"/>.</summary>
    void Show(string workspaceId, ChatFocus focus = ChatFocus.None);

    /// <summary>
    /// True while the panel is expanded; 放大畫面 of the 草圖 tab folds it and unfolds it again. A panel that cannot fold
    /// stays as it is.
    /// </summary>
    bool IsExpanded
    {
        get => true;
        set { }
    }
}

/// <summary>The developer's default browser.</summary>
public interface ILinkOpener
{
    /// <summary>Opens an http or https address; any other is refused and false.</summary>
    bool Open(string url);
}

/// <summary>The 對話 page as other screens use it (the inbox's link of a chat without a workspace).</summary>
public interface IChatsPage
{
    /// <summary>Shows the 對話 page with the session's conversation selected.</summary>
    void Show(Guid sessionId);

    /// <summary>True while the 對話 page is the shown page, where the side panel is hidden.</summary>
    bool IsShown { get; }

    /// <summary>Selects the workspace's row on the 對話 page (open-chat-on-chats); false when no row has it.</summary>
    bool ShowWorkspace(string workspaceId);
}
