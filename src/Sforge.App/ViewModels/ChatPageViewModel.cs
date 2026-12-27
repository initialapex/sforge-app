using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Mentions;
using Sforge.App.Core.Theming;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The conversation in the middle of the 對話 page (chat-page-layout), drawn by the same chat web page as the panel:
/// the selected row's conversation. For a draft and when nothing is selected the app's own new-chat prompt (要做什麼？)
/// stands in the page's place (<see cref="IsNewChat"/>).
/// The page names the shown conversation by the row's key (<see cref="ChatRowViewModel.Key"/>).
/// </summary>
public sealed partial class ChatPageViewModel : ConversationPageClient
{
    private readonly ChatsViewModel _chats;
    private readonly IConversations _conversations;
    private readonly IWorkspaceOpener? _workspaces;

    // The entry the 已開工作區 card of a linked chat follows: the last one when the link was seen.
    private readonly Dictionary<Guid, int?> _cardAfter = [];

    private string _shownKey;

    internal ChatPageViewModel(
        ChatsViewModel chats,
        ThemeService theme,
        Localizer localizer,
        ForgeHub hub,
        IConversations conversations,
        IAgentSessions sessions,
        ILinkOpener links,
        TimeProvider time,
        IWorkspaceOpener? workspaces,
        IClipboardService? clipboard,
        QuestionDesk? desk,
        MessageBoxServices? box,
        SentFiles? sent)
        : base(theme, localizer, hub, sessions, links, time, conversations, clipboard, desk, box, sent)
    {
        _chats = chats;
        _conversations = conversations;
        _workspaces = workspaces;
        _shownKey = SelectedKey(hub.State);
        chats.PropertyChanged += OnChatsChanged;
        Box.Edited += OnBoxEdited;

        // The box needs no page: it is there before the page is.
        ShowBox(hub.State);
    }

    /// <summary>要做什麼？ with the box in the middle, instead of the web page.</summary>
    [ObservableProperty]
    private bool _isNewChat;

    /// <summary>要做什麼？ (chat-new-title).</summary>
    public string NewChatTitle => Localizer.Get("chat.new.title");

    /// <summary>What a chat is for (chat-new-intro).</summary>
    public string NewChatIntro => Localizer.Get("chat.new.intro");

    public override Uri Source => WebPages.ChatPage;

    private ChatRowViewModel? Shown => _chats.Selected is { IsDraft: false } row ? row : null;

    protected override Transcript? TranscriptOf(HubState state) =>
        Shown?.SessionId is { } id ? state.Transcripts.GetValueOrDefault(id) : null;

    protected override HeaderView Header(HubState state)
    {
        if (Shown is not { } row)
        {
            return new HeaderView(null, null, "none", Localizer.Get("chat.state.none"), false, null, SelectedKey(state), new ChatPageView(IsNew: true, IsChat: true));
        }

        var session = state.Sessions.FirstOrDefault(s => s.SessionId == row.SessionId);
        var page = new ChatPageView(IsChat: row.CanDelete, Workspace: Opened(state, row), CanRetry: row.IsFailed, IsReadOnly: row.IsReadOnly);
        return new HeaderView(row.WorkspaceId, row.Title, row.StateKey, row.StateText, IsAtWork(state, session), null, KeyOf(state, row), page, TypingText(state, session));
    }

    internal override BoxView? BoxOf(HubState state)
    {
        IsNewChat = Shown is null;
        if (Shown is not { } row)
        {
            var repository = state.RepositoryPath is { } path ? Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) : string.Empty;
            return new BoxView(
                SelectedKey(state), true, Localizer.Get("chat.new.placeholder"), Localizer.Get("chat.send"), Localizer.Format("chat.new.hint", repository), Mode: ModeView(null));
        }

        return row.IsReadOnly
            ? null
            : new BoxView(
                KeyOf(state, row),
                true,
                Localizer.Get(IsAtWork(state, state.Sessions.FirstOrDefault(s => s.SessionId == row.SessionId)) ? "chat.composer.working" : "chat.composer.label"),
                Localizer.Get("chat.send"),
                Localizer.Get("chat.composer.hint"),
                Warning: !row.CanDelete && row.WorkspaceId is { } id ? OtherAgentTexts.Warning(Localizer, WorkspaceSessions.OtherAgentActiveIn(state, id)) : null,
                Mode: ModeView(row.SessionId));
    }

    // The agent itself, not its background subagents or commands: a message reaches an agent that waits for them.
    private static bool IsAtWork(HubState state, AgentSessionInfo? session) =>
        session is not null && WorkspaceSessions.TurnActivityOf(state, session) is SessionActivity.Working or SessionActivity.Waiting;

    protected override Guid? ShownSession(HubState state) => Shown?.SessionId;

    protected override IReadOnlyList<MentionRepository> RepositoriesOf(HubState state) => MentionRepositories.OfConversation(state, Shown?.WorkspaceId);

    // The draft's row is named after what the box holds, and leaving an empty draft removes it.
    private void OnBoxEdited(object? sender, EventArgs e)
    {
        if (Shown is null)
        {
            _chats.EditDraft(Box.Text, Box.Attachments.FirstOrDefault()?.Name);
        }
    }

    protected override void OnHubChanged(HubChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        foreach (var linked in e.Changes.OfType<ChatLinked>())
        {
            _cardAfter[linked.SessionId] = LastEntry(e.State, linked.SessionId);
        }

        // Another repository, or a group that opened or closed around this one: the conversation has another key.
        if (SelectedKey(e.State) is var key && key != _shownKey)
        {
            _shownKey = key;
            SendConversation();
            return;
        }

        base.OnHubChanged(e);
    }

    protected override void Receive(BridgeMessage message)
    {
        switch (message)
        {
            case StopTurnMessage stop when stop.Conversation == _shownKey && Shown is { SessionId: { } session } row:
                _ = row.CanDelete ? _conversations.StopSessionTurnAsync(session) : _conversations.StopTurnAsync(row.WorkspaceId!);
                break;
            case RetryMessage retry when retry.Conversation == _shownKey:
                _ = _chats.RetryCommand.ExecuteAsync(null);
                break;
            case DismissFailureMessage dismiss when dismiss.Conversation == _shownKey:
                _chats.DismissFailureCommand.Execute(null);
                break;
            case NewChatMessage:
                _chats.NewChatCommand.Execute(null);
                break;
            case OpenWorkspaceMessage open when Shown is not { IsWorkspaceEnded: true }:
                _workspaces?.Open(open.WorkspaceId);
                break;
        }
    }

    public override async Task<MessageSendResult> SendAsync(string key, string message, bool isConfirmed)
    {
        if (key != _shownKey || Hub is null)
        {
            return new MessageSendResult(false);
        }

        if (!isConfirmed && Shown is { CanDelete: false, WorkspaceId: { } workspace }
            && WorkspaceSessions.OtherAgentActiveIn(Hub.State, workspace) is not OtherAgent.None and var other)
        {
            return new MessageSendResult(false, OtherAgentTexts.Question(Localizer, other));
        }

        // The prompt shows with nothing selected too (no chat yet): the list makes it the draft that is sent.
        return new MessageSendResult(await _chats.SendAsync(message).ConfigureAwait(true));
    }

    // Another row, or the draft: the whole conversation; the same row rebuilt: the hub's change sends its head.
    private void OnChatsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ChatsViewModel.Selected))
        {
            return;
        }

        // 新對話 while the prompt shows already (nothing was selected): only its focus.
        var key = SelectedKey(Hub!.State);
        if (key == _shownKey)
        {
            if (_chats.Selected is { IsDraft: true })
            {
                RequestFocus(ChatFocus.Composer);
            }

            return;
        }

        _shownKey = key;
        SendConversation();
        RequestFocus(Shown is null ? ChatFocus.Composer : ChatFocus.End);
    }

    private OpenedWorkspaceView? Opened(HubState state, ChatRowViewModel row)
    {
        if (!row.CanDelete || row.WorkspaceId is not { } id || row.SessionId is not { } session)
        {
            return null;
        }

        if (!_cardAfter.TryGetValue(session, out var after))
        {
            after = LastEntry(state, session);
            _cardAfter[session] = after;
        }

        var workspace = state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.Ordinal));
        var detail = workspace is null ? id : string.Join(" · ", id, workspace.Type, workspace.Phase);
        return new OpenedWorkspaceView(id, workspace?.Title ?? id, detail, row.IsChipNew, after)
        {
            EndedText = row.IsWorkspaceEnded ? row.WorkspaceChip : null,
        };
    }

    private static int? LastEntry(HubState state, Guid session) => state.Transcripts.GetValueOrDefault(session)?.Entries.LastOrDefault()?.Id;

    // Every row, each draft too, is shown under its own key; nothing selected is the prompt of the next draft.
    private string SelectedKey(HubState state) => _chats.Selected is { } row ? KeyOf(state, row) : _chats.NextDraftKey;

    // Only the key of a workspace's row can name a row of another repository too.
    private static string KeyOf(HubState state, ChatRowViewModel row) =>
        row is { IsDraft: false, CanDelete: false } ? InGroup(state, row.Key) ?? row.Key : row.Key;
}
