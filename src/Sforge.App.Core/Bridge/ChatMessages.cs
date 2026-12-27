using System.Text.Json.Serialization;
using Sforge.App.Core.Chat;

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

    /// <summary>An AskUserQuestion prompt that waits for answers; <see cref="EntryView.Ask"/> is set (ask-mockup).</summary>
    Ask,

    /// <summary>An answered AskUserQuestion prompt: 你回答了 with each question's answer in <see cref="EntryView.Ask"/>.</summary>
    Answered,
}

/// <summary>The colour of a tool's result: it runs, it ended well, or it failed.</summary>
public enum EntryTone
{
    Busy,
    Good,
    Bad,
}

/// <summary>
/// The waiting permission card, with the inbox's texts and rules (permission-card-shared). A prompt that offers
/// "allow for this session" has <see cref="AllowSessionLabel"/> (這段 session 都允許 &lt;rule&gt;) and the rule alone in
/// <see cref="SessionRuleText"/>; both are null when it offers allow once only. <see cref="IsCommand"/> is false when
/// <see cref="CommandText"/> is another tool's input instead of a shell command.
/// </summary>
public sealed record PermissionView(
    string RequestId,
    string KindText,
    string ToolText,
    string CommandText,
    string? ReasonText,
    bool IsRisky,
    bool IsDenyDefault,
    string AllowLabel,
    string? AllowSessionLabel = null,
    string? SessionRuleText = null,
    bool IsCommand = true)
{
    /// <summary>未檢查: guard does not check this tool; the card has no default button (unchecked-tools).</summary>
    public bool IsUnchecked { get; init; }

    /// <summary>The reminder of an unchecked card; null otherwise.</summary>
    public string? NoticeText { get; init; }

    /// <summary>guard's reasons, one per rule; <see cref="ReasonText"/> is all of them as one text. Null without a reason.</summary>
    public IReadOnlyList<PermissionReason>? Reasons { get; init; }

    /// <summary>The agent's own description of the call, as it wrote it; null without one (agent-description).</summary>
    public string? DescriptionText { get; init; }

    /// <summary>What the call does (readable-input). For a command: the input's other fields, or null without any.</summary>
    public PermissionContent? Content { get; init; }

    /// <summary>這個請求已經取消，你的回答沒有送出。 once an answer was refused; null otherwise.</summary>
    public string? SendErrorText { get; init; }

    /// <summary>The reason for denying that the developer has begun; null without one (drafts-in-hub).</summary>
    public string? DenyReason { get; init; }
}

/// <summary>One rule of guard: its text in the interface language, and guard's own sentences below it (guard-reason-detail).</summary>
public sealed record PermissionReason(string Text, IReadOnlyList<string> Originals);

/// <summary>What the content of a permission card is.</summary>
public enum PermissionContentKind
{
    Edit,
    Write,
    Notebook,
    Fields,

    /// <summary>An input of an unknown shape, shown as it is.</summary>
    Raw,
}

/// <summary>A tool's input as the card shows it: the action and file, then the lines, then the fields without a place of their own.</summary>
public sealed record PermissionContent(
    PermissionContentKind Kind,
    string? ActionText,
    string? Path,
    string? SummaryText,
    IReadOnlyList<PermissionLine> Lines,
    IReadOnlyList<PermissionField> Fields);

public enum PermissionLineKind
{
    Same,
    Removed,
    Added,
}

public sealed record PermissionLine(PermissionLineKind Kind, string Text);

public sealed record PermissionField(string Name, string Value);

/// <summary>
/// One entry as the page shows it. <see cref="Result"/> and <see cref="Tone"/> are a tool's result side;
/// <see cref="At"/> is set when the page adds the relative time to the text. <see cref="DataId"/> names a line the checks look
/// for (chat-mode-line, perm-answer-&lt;request&gt;: gui-design); the page names other entries by their id.
/// <see cref="Argument"/> is a tool's argument without the tool's name, for its copy button; <see cref="IsCommand"/> says
/// that it is a shell command. <see cref="IsDetailCut"/> says that <see cref="Detail"/> has only the output's last lines.
/// </summary>
public sealed record EntryView(
    int Id,
    EntryKind Kind,
    string Text,
    string? Detail = null,
    string? Result = null,
    EntryTone? Tone = null,
    DateTimeOffset? At = null,
    PermissionView? Permission = null,
    string? DataId = null,
    AskView? Ask = null,
    string? Argument = null,
    bool IsCommand = false,
    bool IsDetailCut = false)
{
    /// <summary>The last line of a failure's output; <see cref="Detail"/> is all that was kept (failure-last-line).</summary>
    public string? LastLine { get; init; }

    /// <summary>沒有留下任何輸出。 for a session that ended without one (empty-stderr); null otherwise.</summary>
    public string? NoOutputText { get; init; }
}

/// <summary>
/// The question card of an AskUserQuestion prompt (ask-mockup): <see cref="Title"/> is agent 問你 N 個問題 while it
/// waits and 你回答了 once answered. A withdrawn prompt whose answers were begun has it too, on its line, until the
/// developer closes it: the title says that they were not sent (cancelled-kept).
/// </summary>
public sealed record AskView(string RequestId, string Title, IReadOnlyList<AskQuestionView> Questions)
{
    /// <summary>The countdown of the picked answer; null when none runs.</summary>
    public AskCountdownView? Countdown { get; init; }

    /// <summary>Why the last send did not reach the agent; null otherwise.</summary>
    public string? SendErrorText { get; init; }

    /// <summary>Always null: a question of the chat is whole, for no other card shows beside it (chat-place decision).</summary>
    public string? LeftText { get; init; }
}

/// <summary>"將送出：X" and when it is sent; <see cref="HeldSeconds"/> is what is left while it is held (undo-on-leave).</summary>
public sealed record AskCountdownView(string Text, DateTimeOffset EndsAt, int? HeldSeconds = null);

/// <summary>What the card of one question shows, the same as the workshop's card (shared-layout).</summary>
public sealed record AskContentView(string Question, IReadOnlyList<AskOptionContentView> Options)
{
    public string? Cause { get; init; }

    /// <summary>What the agent wrote before it asked, when the question has no cause.</summary>
    public string? Background { get; init; }

    public string? Why { get; init; }

    /// <summary>The recommendation as written, when no option can be marked with it.</summary>
    public string? RecommendText { get; init; }

    /// <summary>Why no option is marked with <see cref="RecommendText"/>; null without it.</summary>
    public string? RecommendNote { get; init; }

    /// <summary>Says that the format cannot be read; null when it can.</summary>
    public string? HintText { get; init; }
}

/// <summary>What one option tile shows; the page answers with its place.</summary>
public sealed record AskOptionContentView(string Label, IReadOnlyList<string> Pros, IReadOnlyList<string> Cons, string? Description, bool IsRecommended, string? Preview);

/// <summary>One question; <see cref="Answer"/> is the developer's answer once the prompt is answered, or the one begun when it was withdrawn.</summary>
public sealed record AskQuestionView(string Header, string Question, bool MultiSelect, IReadOnlyList<AskOptionView> Options, string? Answer = null)
{
    /// <summary>What the card shows; null once the prompt is answered.</summary>
    public AskContentView? Content { get; init; }

    /// <summary>The answer begun on any screen (drafts-in-hub); null when there is none.</summary>
    public AskDraftView? Draft { get; init; }
}

/// <summary>The places of the picked options, and the text of 其他, null when it is not picked.</summary>
public sealed record AskDraftView(IReadOnlyList<int> Options, string? Other = null);

/// <summary>One option tile: the label in bold, the description under it.</summary>
public sealed record AskOptionView(string Label, string? Description);

/// <summary>
/// The message box. <see cref="Prefill"/> is the text it starts with (start-message); <see cref="Warning"/> shows
/// above it (terminal-also-running); <see cref="Hint"/> replaces the page's own hint under it; <see cref="Mode"/> is the
/// permission mode button at its bottom left (gui-design).
/// </summary>
public sealed record ComposerView(
    bool IsEnabled,
    string Placeholder,
    string ButtonText,
    string? Prefill = null,
    string? Warning = null,
    string? Hint = null,
    PermissionModeView? Mode = null);

/// <summary>
/// The permission mode button and its menu (mode-switch, gui-design): <see cref="Mode"/> is the mode the session's claude
/// runs in, or the default when no claude runs; <see cref="Text"/> is the button's text, the mode's name or
/// 切換到&lt;mode&gt;… while <see cref="IsSwitching"/>. <see cref="Error"/> is the line of a switch that failed, with
/// <see cref="RetryText"/> (再試一次); both null otherwise.
/// </summary>
/// <remarks>The page compares heads: give the same <see cref="Choices"/> list each time, so an unchanged head stays equal.</remarks>
public sealed record PermissionModeView(
    PermissionMode Mode,
    string Label,
    string Text,
    bool IsSwitching,
    string MenuTitle,
    IReadOnlyList<PermissionModeChoice> Choices,
    string? Error = null,
    string? RetryText = null);

/// <summary>One entry of the permission mode menu: the mode, its name and its one-line detail.</summary>
public sealed record PermissionModeChoice(PermissionMode Mode, string Text, string Detail);

/// <summary>
/// The head of the panel: the workspace, its state (none, working, waiting, idle, failed), whether 停止 shows, a
/// notice in place of or under the conversation, and the composer (null before any workspace is picked).
/// <see cref="Conversation"/> is the key the page sends back with what it asks of the shown conversation; null means
/// <see cref="WorkspaceId"/> is the key. <see cref="Page"/> is what differs between the pages that show a conversation.
/// <see cref="TypingText"/> is the typing line while only subagents work or background commands run
/// (typing-subagent, waiting-text decisions); null means the page's default, agent 正在工作….
/// </summary>
public sealed record HeaderView(
    string? WorkspaceId,
    string? Title,
    string StateKey,
    string StateText,
    bool CanStop,
    string? Notice,
    ComposerView? Composer,
    string? Conversation = null,
    ChatPageView? Page = null,
    string? TypingText = null);

/// <summary>
/// What the 對話 page shows besides the conversation (chat-page-layout): the new-chat prompt (要做什麼？), whether the
/// conversation is a chat (no lead role), the workspace a chat opened, 再試一次 on its failure card, and the read-only
/// note with 開新對話 in place of the composer.
/// </summary>
public sealed record ChatPageView(bool IsNew = false, bool IsChat = false, OpenedWorkspaceView? Workspace = null, bool CanRetry = false, bool IsReadOnly = false)
{
    /// <summary>True beside the workspace list, whose header has the title: the page's own head keeps the state and 停止.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HidesTitle { get; init; }
}

/// <summary>
/// The workspace a chat opened: its header chip and the green 已開工作區 card, which follows entry
/// <see cref="AfterEntry"/> (at the end when null). <see cref="IsNew"/> is green until the conversation is opened.
/// </summary>
public sealed record OpenedWorkspaceView(string Id, string Title, string Detail, bool IsNew, int? AfterEntry)
{
    /// <summary>已結束 once the workspace has ended: the chip and the card show it and open nothing; null while it is listed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EndedText { get; init; }
}

/// <summary>Where the page scrolls to and what it focuses.</summary>
public enum ChatFocus
{
    None,

    /// <summary>The waiting permission card, with its default button focused.</summary>
    Permission,

    /// <summary>The end of the conversation.</summary>
    End,

    /// <summary>The message box.</summary>
    Composer,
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
/// App to page: what became of the <see cref="SendMessage"/> of a conversation; the page empties that composer only
/// when it was sent. Every send gets exactly one answer: this or <see cref="ConfirmStartMessage"/>. It names the
/// conversation as the send did.
/// </summary>
public sealed record SendResultMessage(string? WorkspaceId, bool Sent, string? Conversation = null) : BridgeMessage;

/// <summary>App to page: ask once more before starting next to a terminal agent; yes sends the text again, confirmed.</summary>
public sealed record ConfirmStartMessage(string? WorkspaceId, string Question, string? Conversation = null) : BridgeMessage;

/// <summary>
/// Page to app: the composer's text; it starts the session when there is none. It names the conversation by the
/// header's <see cref="HeaderView.WorkspaceId"/> and <see cref="HeaderView.Conversation"/>.
/// </summary>
public sealed record SendMessage(string? WorkspaceId, string Text, bool Confirmed = false, string? Conversation = null) : BridgeMessage;

/// <summary>Page to app: 停止.</summary>
public sealed record StopTurnMessage(string? WorkspaceId, string? Conversation = null) : BridgeMessage;

/// <summary>
/// Page to app: the answer to a permission card; <see cref="Reason"/> goes with a denial; <see cref="ForSession"/> is
/// "這段 session 都允許", which allows and adds the card's rule for the session.
/// </summary>
public sealed record AnswerMessage(string RequestId, bool Allow, string? Reason = null, bool ForSession = false) : BridgeMessage;

/// <summary>
/// From the page: 送出回答 on a question card. <see cref="Answers"/> has one entry per question, in the card's order.
/// </summary>
public sealed record AskAnswerMessage(string RequestId, IReadOnlyList<AskPick> Answers) : BridgeMessage;

/// <summary>From the page: the pick of one question changed; <see cref="Question"/> and <see cref="Options"/> are places.</summary>
public sealed record AskPickMessage(string RequestId, int Question, IReadOnlyList<int> Options, string? Other = null) : BridgeMessage;

/// <summary>From the page: 復原 of the countdown.</summary>
public sealed record AskUndoMessage(string RequestId) : BridgeMessage;

/// <summary>From the page: 立即送出.</summary>
public sealed record AskSendNowMessage(string RequestId) : BridgeMessage;

/// <summary>From the page: the pointer or the focus came to the countdown, or left it (pause-area).</summary>
public sealed record AskHoldMessage(string RequestId, bool Held) : BridgeMessage;

/// <summary>What the developer chose for one question: the picked labels, and 其他's text when 其他 is picked.</summary>
public sealed record AskPick(IReadOnlyList<string> Picked, string? Other = null);

/// <summary>
/// Page to app: a mode picked in the permission mode menu of the conversation it names (as <see cref="SendMessage"/>
/// does): it becomes the default, and a running claude switches to it.
/// </summary>
public sealed record PermissionModeMessage(string? WorkspaceId, PermissionMode Mode, string? Conversation = null) : BridgeMessage;

/// <summary>Page to app: 再試一次 on the failed switch line: the switch that failed is sent again.</summary>
public sealed record PermissionModeRetryMessage(string? WorkspaceId, string? Conversation = null) : BridgeMessage;

/// <summary>
/// Page to app: a copy button was pressed; <see cref="Text"/> goes on the clipboard as it is. Every copy gets exactly one
/// <see cref="CopyResultMessage"/> with the same <see cref="Id"/>.
/// </summary>
public sealed record CopyMessage(string Id, string Text) : BridgeMessage;

/// <summary>App to page: whether the text of the <see cref="CopyMessage"/> reached the clipboard.</summary>
public sealed record CopyResultMessage(string Id, bool Copied) : BridgeMessage;

/// <summary>Page to app: a link in agent text was clicked (markdown-links).</summary>
public sealed record OpenLinkMessage(string Url) : BridgeMessage;

/// <summary>
/// Page to app: what the new-chat prompt holds now, so leaving it empty removes the draft (chat-page-layout).
/// <see cref="Conversation"/> is the key of the draft it belongs to; null from a page that does not name it.
/// </summary>
public sealed record DraftMessage(string Text, string? Conversation = null) : BridgeMessage;

/// <summary>Page to app: 再試一次 on the failure card of the conversation.</summary>
public sealed record RetryMessage(string Conversation) : BridgeMessage;

/// <summary>Page to app: 不用處理 on the failure card of the conversation, next to 再試一次 (chat-failure-dismiss).</summary>
public sealed record DismissFailureMessage(string Conversation) : BridgeMessage;

/// <summary>Page to app: the reason in the box of 拒絕… changed; the app keeps it for every screen that shows the prompt (drafts-in-hub).</summary>
public sealed record DenyReasonMessage(string RequestId, string Reason) : BridgeMessage;

/// <summary>Page to app: 關閉 on a permission card whose answer was refused (refused-in-hub).</summary>
public sealed record DismissPermissionMessage(string RequestId) : BridgeMessage;

/// <summary>Page to app: 開新對話 under a read-only chat.</summary>
public sealed record NewChatMessage : BridgeMessage;

/// <summary>Page to app: 到工作區 or the header chip: the workspace's detail page.</summary>
public sealed record OpenWorkspaceMessage(string WorkspaceId) : BridgeMessage;
