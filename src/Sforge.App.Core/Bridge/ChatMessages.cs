namespace Sforge.App.Core.Bridge;

/// <summary>What a conversation entry looks like on the page.</summary>
public enum EntryKind
{
    /// <summary>The developer's message, plain text.</summary>
    Me,

    /// <summary>The agent's text, markdown.</summary>
    Agent,

    /// <summary>A tool call: one line that expands to <see cref="EntryView.Detail"/>.</summary>
    Tool,

    /// <summary>A permission prompt that waits; <see cref="EntryView.Permission"/> is set.</summary>
    Permission,

    /// <summary>A quiet line in the middle: an answered prompt, a turn's end.</summary>
    Line,

    /// <summary>A turn or session that ended with an error; <see cref="EntryView.Detail"/> is its output.</summary>
    Failure,
}

/// <summary>The colour of a tool's result: it runs, it ended well, or it failed.</summary>
public enum EntryTone
{
    Busy,
    Good,
    Bad,
}

/// <summary>The waiting permission card, with the inbox's texts and rules (permission-card-shared).</summary>
public sealed record PermissionView(
    string RequestId,
    string KindText,
    string ToolText,
    string CommandText,
    string? ReasonText,
    bool IsRisky,
    bool IsDenyDefault,
    string AllowLabel);

/// <summary>
/// One entry as the page shows it. <see cref="Result"/> and <see cref="Tone"/> are a tool's result side;
/// <see cref="At"/> is set when the page adds the relative time to the text.
/// </summary>
public sealed record EntryView(
    int Id,
    EntryKind Kind,
    string Text,
    string? Detail = null,
    string? Result = null,
    EntryTone? Tone = null,
    DateTimeOffset? At = null,
    PermissionView? Permission = null);

/// <summary>
/// The message box. <see cref="Prefill"/> is the text it starts with (start-message); <see cref="Warning"/> shows
/// above it (terminal-also-running).
/// </summary>
public sealed record ComposerView(bool IsEnabled, string Placeholder, string ButtonText, string? Prefill = null, string? Warning = null);

/// <summary>
/// The head of the panel: the workspace, its state (none, working, waiting, idle, failed), whether 停止 shows, a
/// notice in place of or under the conversation, and the composer (null before any workspace is picked).
/// </summary>
public sealed record HeaderView(string? WorkspaceId, string? Title, string StateKey, string StateText, bool CanStop, string? Notice, ComposerView? Composer);

/// <summary>Where the page scrolls to and what it focuses.</summary>
public enum ChatFocus
{
    None,

    /// <summary>The waiting permission card, with its default button focused.</summary>
    Permission,

    /// <summary>The end of the conversation.</summary>
    End,
}

/// <summary>App to page: everything of the shown workspace; it replaces what the page shows.</summary>
public sealed record ConversationMessage(HeaderView Header, IReadOnlyList<EntryView> Entries) : BridgeMessage;

/// <summary>App to page: the head changed, the entries did not.</summary>
public sealed record HeaderMessage(HeaderView Header) : BridgeMessage;

/// <summary>App to page: one entry of the shown conversation is new or changed.</summary>
public sealed record EntryMessage(EntryView Entry) : BridgeMessage;

/// <summary>App to page: scroll to and focus something in the shown conversation.</summary>
public sealed record FocusMessage(ChatFocus Target) : BridgeMessage;

/// <summary>
/// App to page: what became of the <see cref="SendMessage"/> of a workspace; the page empties that composer only when
/// it was sent. Every send gets exactly one answer: this or <see cref="ConfirmStartMessage"/>.
/// </summary>
public sealed record SendResultMessage(string WorkspaceId, bool Sent) : BridgeMessage;

/// <summary>App to page: ask once more before starting next to a terminal agent; yes sends the text again, confirmed.</summary>
public sealed record ConfirmStartMessage(string WorkspaceId, string Question) : BridgeMessage;

/// <summary>Page to app: the composer's text; it starts the session when there is none.</summary>
public sealed record SendMessage(string WorkspaceId, string Text, bool Confirmed = false) : BridgeMessage;

/// <summary>Page to app: 停止.</summary>
public sealed record StopTurnMessage(string WorkspaceId) : BridgeMessage;

/// <summary>Page to app: the answer to a permission card; <see cref="Reason"/> goes with a denial.</summary>
public sealed record AnswerMessage(string RequestId, bool Allow, string? Reason = null) : BridgeMessage;

/// <summary>Page to app: a link in agent text was clicked (markdown-links).</summary>
public sealed record OpenLinkMessage(string Url) : BridgeMessage;
