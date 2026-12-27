using System.ComponentModel;
using System.IO;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The conversation in the middle of the 對話 page (chat-page-layout), drawn by the same chat web page as the panel:
/// the selected row's conversation, or the new-chat prompt (要做什麼？) for the draft and when nothing is selected.
/// The page names the shown conversation by the row's key (<see cref="ChatRowViewModel.Key"/>).
/// </summary>
public sealed class ChatPageViewModel : ConversationPageClient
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
        QuestionDesk? desk)
        : base(theme, localizer, hub, sessions, links, time, conversations, clipboard, desk)
    {
        _chats = chats;
        _conversations = conversations;
        _workspaces = workspaces;
        _shownKey = SelectedKey(hub.State);
        chats.PropertyChanged += OnChatsChanged;
    }

    public override Uri Source => WebPages.ChatPage;

    private ChatRowViewModel? Shown => _chats.Selected is { IsDraft: false } row ? row : null;

    protected override Transcript? TranscriptOf(HubState state) =>
        Shown?.SessionId is { } id ? state.Transcripts.GetValueOrDefault(id) : null;

    protected override HeaderView Header(HubState state)
    {
        if (Shown is not { } row)
        {
            var repository = state.RepositoryPath is { } path ? Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) : string.Empty;
            var prompt = new ComposerView(true, Localizer.Get("chat.new.placeholder"), Localizer.Get("chat.send"), Hint: Localizer.Format("chat.new.hint", repository), Mode: ModeView(null));
            return new HeaderView(null, null, "none", Localizer.Get("chat.state.none"), false, null, prompt, SelectedKey(state), new ChatPageView(IsNew: true, IsChat: true));
        }

        // The agent itself, not its background subagents or commands: a message reaches an agent that waits for them.
        var session = state.Sessions.FirstOrDefault(s => s.SessionId == row.SessionId);
        var atWork = session is not null
            && WorkspaceSessions.TurnActivityOf(state, session) is SessionActivity.Working or SessionActivity.Waiting;
        var composer = row.IsReadOnly
            ? null
            : new ComposerView(
                true,
                Localizer.Get(atWork ? "chat.composer.working" : "chat.composer.label"),
                Localizer.Get("chat.send"),
                Warning: !row.CanDelete && row.WorkspaceId is { } id ? OtherAgentTexts.Warning(Localizer, WorkspaceSessions.OtherAgentActiveIn(state, id)) : null,
                Hint: Localizer.Get("chat.page.hint"),
                Mode: ModeView(row.SessionId));
        var page = new ChatPageView(IsChat: row.CanDelete, Workspace: Opened(state, row), CanRetry: row.IsFailed, IsReadOnly: row.IsReadOnly);
        return new HeaderView(row.WorkspaceId, row.Title, row.StateKey, row.StateText, atWork, null, composer, KeyOf(state, row), page, TypingText(state, session));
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
            case SendMessage send:
                // Never throws: the conversations answer false instead.
                _ = SendAsync(send);
                break;
            case StopTurnMessage stop when stop.Conversation == _shownKey && Shown is { SessionId: { } session } row:
                _ = row.CanDelete ? _conversations.StopSessionTurnAsync(session) : _conversations.StopTurnAsync(row.WorkspaceId!);
                break;
            // Only the shown draft's: a late message of a draft left since changes nothing.
            case DraftMessage draft when Shown is null && (draft.Conversation ?? _shownKey) == _shownKey:
                _chats.DraftText = draft.Text;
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
            case PermissionModeMessage pick:
                PickPermissionMode(pick);
                break;
            case PermissionModeRetryMessage retry:
                RetryPermissionMode(retry);
                break;
        }
    }

    // mode-switch: the pick becomes the default; a running claude of the shown chat switches to it.
    private void PickPermissionMode(PermissionModeMessage pick)
    {
        if (pick.Conversation == _shownKey)
        {
            PickMode(Shown?.SessionId, pick.Mode);
        }
    }

    // 再試一次: the switch that failed is sent again.
    private void RetryPermissionMode(PermissionModeRetryMessage retry)
    {
        if (retry.Conversation == _shownKey)
        {
            RetryMode(Shown?.SessionId);
        }
    }

    // Every send gets exactly one answer, with the conversation it named: the page waits for it.
    private async Task SendAsync(SendMessage message)
    {
        var key = message.Conversation;
        if (key != _shownKey || Hub is null || string.IsNullOrWhiteSpace(message.Text))
        {
            Post(new SendResultMessage(message.WorkspaceId, false, key));
            return;
        }

        var row = Shown;
        if (!message.Confirmed && row is { CanDelete: false, WorkspaceId: { } workspace }
            && WorkspaceSessions.OtherAgentActiveIn(Hub.State, workspace) is not OtherAgent.None and var other)
        {
            Post(new ConfirmStartMessage(workspace, OtherAgentTexts.Question(Localizer, other), key));
            return;
        }

        // The prompt shows with nothing selected too (no chat yet): the list makes it the draft that is sent.
        var sent = await _chats.SendAsync(message.Text).ConfigureAwait(true);
        Post(new SendResultMessage(message.WorkspaceId, sent, key));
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
