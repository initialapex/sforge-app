using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Messages;
using Sforge.App.Core.Theming;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The 對話 page (chat-page-layout): one list of the repository's chats and workspace conversations, newest activity
/// first, with the new-chat draft, search, in-row delete, retry, and read-only chats; the conversation of the selected
/// row is drawn by the chat web page. A singleton that subscribes to the hub once.
/// </summary>
public sealed partial class ChatsViewModel : ObservableObject, IChatsPage
{
    private const string DraftKey = "ChatRow-draft";

    private readonly ForgeHub _hub;
    private readonly IConversations _conversations;
    private readonly IAgentSessions _sessions;
    private readonly IClaudeTranscripts _transcripts;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    // The rows as last built, by key: a rebuild updates the row of the same key in place, so the list keeps its
    // selection and focus while the conversation's state changes.
    private readonly Dictionary<string, ChatRowViewModel> _built = new(StringComparer.Ordinal);

    // Chats linked while the app runs whose conversation has not been opened since (the green chip).
    private readonly HashSet<Guid> _newLinks = [];

    // Whether Claude Code still has a transcript, by the id a resume would continue; a file search per row and event
    // is too slow for a list that keeps every chat.
    private readonly Dictionary<string, bool> _transcriptKnown = new(StringComparer.OrdinalIgnoreCase);

    private readonly IWorkspaceOpener? _workspaces;
    private readonly INavigationService? _navigation;

    // The unsent texts of the shown repository, and those of the group's other ones; they live only while the app runs.
    private readonly KeptByRepository<UnsentChats> _keptUnsent;
    private UnsentChats _unsent;

    // Draft keys handed out in this run: a key is never given twice, or the page would bring back a deleted draft's
    // text that it still keeps under that key.
    private int _draftCount;

    private string? _confirmingKey;
    private bool _building;

    public ChatsViewModel(
        ForgeHub hub,
        IConversations conversations,
        IAgentSessions sessions,
        IClaudeTranscripts transcripts,
        Localizer localizer,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(transcripts);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _keptUnsent = new(hub.State.RepositoryPath);
        _unsent = new(NewDraftKey());
        _conversations = conversations;
        _sessions = sessions;
        _transcripts = transcripts;
        _localizer = localizer;
        _time = time;
        NewChatText = localizer.Get("chats.new");
        SearchHint = localizer.Get("chats.search");
        EmptyText = localizer.Get("chats.empty");
        ClearSearchText = localizer.Get("chats.clearSearch");
        DeleteText = localizer.Get("chats.delete");
        CancelText = localizer.Get("chats.delete.cancel");
        DeleteTip = localizer.Get("chats.delete.tip");
        hub.Changed += (_, e) =>
        {
            foreach (var linked in e.Changes.OfType<ChatLinked>().Where(l => Selected?.SessionId != l.SessionId))
            {
                _newLinks.Add(linked.SessionId);
            }

            // A piece of text changes no row but its time, which the next event brings.
            if (e.Input is not ChatEventReceived { Event: TextDelta })
            {
                Build(e.State);
            }
        };
        Build(hub.State);
    }

    /// <summary>
    /// The app's constructor: also the conversation in the middle (<see cref="Page"/>), the workspace chip and
    /// 到工作區 (<paramref name="workspaces"/>), and the page opened from other screens (<paramref name="navigation"/>).
    /// </summary>
    public ChatsViewModel(
        ForgeHub hub,
        IConversations conversations,
        IAgentSessions sessions,
        IClaudeTranscripts transcripts,
        Localizer localizer,
        TimeProvider time,
        ThemeService theme,
        ILinkOpener links,
        IWorkspaceOpener workspaces,
        INavigationService navigation,
        IClipboardService? clipboard = null,
        QuestionDesk? desk = null,
        MessageBoxServices? box = null,
        SentFiles? sent = null)
        : this(hub, conversations, sessions, transcripts, localizer, time)
    {
        _workspaces = workspaces;
        _navigation = navigation;

        // After the list subscribed to the hub: the page reads the rows the list has just rebuilt.
        Page = new ChatPageViewModel(this, theme, localizer, hub, conversations, sessions, links, time, workspaces, clipboard, desk, box, sent);
    }

    /// <summary>The conversation of the selected row, drawn by the chat web page; null where there is no page.</summary>
    public ChatPageViewModel? Page { get; }

    /// <summary>新對話.</summary>
    public string NewChatText { get; }

    /// <summary>搜尋對話（Ctrl+F）.</summary>
    public string SearchHint { get; }

    /// <summary>還沒有對話。…</summary>
    public string EmptyText { get; }

    /// <summary>清除搜尋.</summary>
    public string ClearSearchText { get; }

    /// <summary>刪除, in a row's question.</summary>
    public string DeleteText { get; }

    /// <summary>取消, in a row's question.</summary>
    public string CancelText { get; }

    /// <summary>刪除對話（Delete）: the tooltip and name of a row's delete button.</summary>
    public string DeleteTip { get; }

    /// <summary>The rows the search lets through; the draft rows first, newest first.</summary>
    public ObservableCollection<ChatRowViewModel> Rows { get; } = [];

    /// <summary>The row whose conversation shows in the middle; a draft row shows the new-chat prompt, focused.</summary>
    [ObservableProperty]
    private ChatRowViewModel? _selected;

    /// <summary>The search box (Ctrl+F): matches the title and the last reply's first line, case-insensitive.</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>
    /// What the selected draft's prompt box holds (the next draft's when nothing is selected); a draft left while it
    /// is empty goes away.
    /// </summary>
    public string DraftText
    {
        get => SelectedDraft?.Text ?? _unsent.PendingText;
        set => EditDraft(value, null);
    }

    /// <summary>What the selected draft's box holds: its text, and the name of its first attachment.</summary>
    internal void EditDraft(string text, string? attachment)
    {
        if (SelectedDraft is { } draft)
        {
            if ((text, attachment) == (draft.Text, draft.Attachment))
            {
                return;
            }

            // Its row's title and delete follow.
            (draft.Text, draft.Attachment) = (text, attachment);
            Build(_hub.State);
        }
        else if ((text, attachment) == (_unsent.PendingText, _unsent.PendingAttachment))
        {
            return;
        }
        else
        {
            (_unsent.PendingText, _unsent.PendingAttachment) = (text, attachment);
        }

        OnPropertyChanged(nameof(DraftText));
    }

    /// <summary>The key the next draft gets: the prompt's key while nothing is selected.</summary>
    internal string NextDraftKey => _unsent.NextKey;

    private string NewDraftKey() => ++_draftCount == 1 ? DraftKey : DraftKey + "-" + _draftCount;

    private DraftSlot? SelectedDraft => Selected is { IsDraft: true } row ? _unsent.Drafts.Find(d => d.Key == row.Key) : null;

    /// <summary>True when the repository has no chat and no workspace conversation (還沒有對話。…).</summary>
    [ObservableProperty]
    private bool _isEmpty;

    /// <summary>True when at least one conversation exists and the search lets none of them through.</summary>
    [ObservableProperty]
    private bool _isNoMatch;

    /// <summary>沒有符合「…」的對話。</summary>
    [ObservableProperty]
    private string _noMatchText = string.Empty;

    /// <summary>
    /// Sends the prompt of the selected row: a draft starts a new chat in the repository's root, a chat gets the text as
    /// its next message. With nothing selected the prompt is the next draft's. False when nothing was sent.
    /// </summary>
    public async Task<bool> SendAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        // The prompt with nothing selected (no chat yet) becomes the draft that is sent, under the key it showed.
        if (Selected is null)
        {
            Select(AddPendingDraft());
        }

        if (Selected is not { IsReadOnly: false } row)
        {
            return false;
        }

        if (row.IsDraft)
        {
            // Its draft is one of these also when the developer is in another repository once the chat has started.
            var (home, unsent) = (RepositoryHome.Of(_hub), _unsent);
            var before = _hub.State.Sessions.Select(s => s.SessionId).ToHashSet();
            var started = await _conversations.StartChatAsync(text).ConfigureAwait(true) ?? FailedStart(_hub.State, home.Repository, before, text)?.SessionId;
            if (started is not { } id)
            {
                return false;
            }

            // The new chat's row takes this draft's place as soon as the hub has it; other drafts stay. One whose claude did
            // not start holds the message, the reason and 再試一次, so it is shown too.
            unsent.Drafts.RemoveAll(d => d.Key == row.Key);
            unsent.SelectWhenListed = id;
            Build(_hub.State);
            OnPropertyChanged(nameof(DraftText));
            return true;
        }

        return row.SessionId is { } session && row.CanDelete
            ? await _conversations.SendToSessionAsync(session, text).ConfigureAwait(true)
            : row.WorkspaceId is { } workspace && await _conversations.SendAsync(workspace, text).ConfigureAwait(true);
    }

    /// <summary>The chat that the app could not start with this first message: the hub keeps it as failed.</summary>
    /// <param name="before">The sessions that were there before the start.</param>
    internal static AgentSessionInfo? FailedStart(HubState state, string? repository, HashSet<Guid> before, string text) =>
        state.Sessions.LastOrDefault(s =>
            s is { IsChat: true, State: AgentSessionState.Failed }
            && !before.Contains(s.SessionId)
            && (s.Repository is null || repository is null || RepositoryPaths.Same(s.Repository, repository))
            && state.Transcripts.GetValueOrDefault(s.SessionId)?.Entries.OfType<DeveloperMessage>().FirstOrDefault() is { } first
            && IsSameMessage(first.Text, text));

    // A session keeps the pasted pictures in a folder of its own, so their paths differ from the ones in the box.
    private static bool IsSameMessage(string sent, string written)
    {
        if (sent == written)
        {
            return true;
        }

        var (one, other) = (MessageFormat.Parse(sent), MessageFormat.Parse(written));
        return one.Text == other.Text && one.Attachments.Select(NameOf).SequenceEqual(other.Attachments.Select(NameOf));

        static (AttachmentKind, string) NameOf(Attachment attachment) =>
            (attachment.Kind, attachment.Kind == AttachmentKind.Image ? Path.GetFileName(attachment.Path) : attachment.Path);
    }

    /// <summary>
    /// 新對話: an empty draft row on top, selected, and the new-chat prompt (Ctrl+N goes through the shell). Drafts
    /// that hold text stay as their own rows; an empty draft is reused.
    /// </summary>
    [RelayCommand]
    private void NewChat()
    {
        // Text typed with nothing selected is the next draft's: it keeps that draft as a row.
        if (Selected is null && !(string.IsNullOrWhiteSpace(_unsent.PendingText) && _unsent.PendingAttachment is null))
        {
            AddPendingDraft();
        }

        Select(_unsent.Drafts.Find(d => d.IsEmpty) ?? AddDraft(string.Empty, null));
    }

    private DraftSlot AddPendingDraft()
    {
        var draft = AddDraft(_unsent.PendingText, _unsent.PendingAttachment);
        (_unsent.PendingText, _unsent.PendingAttachment) = (string.Empty, null);
        return draft;
    }

    private DraftSlot AddDraft(string text, string? attachment)
    {
        var draft = new DraftSlot(_unsent.NextKey) { Text = text, Attachment = attachment };
        _unsent.NextKey = NewDraftKey();
        _unsent.Drafts.Insert(0, draft);
        return draft;
    }

    private void Select(DraftSlot draft)
    {
        Build(_hub.State);
        Selected = Rows.First(r => r.Key == draft.Key);
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    /// <summary>
    /// Shows the 對話 page on the session's conversation (a row of a chat without a workspace); the search
    /// is cleared so the row is in the list.
    /// </summary>
    public void Show(Guid sessionId)
    {
        SearchText = string.Empty;
        var key = ChatKey(sessionId);
        var row = Rows.FirstOrDefault(r => r.Key == key) ?? Rows.FirstOrDefault(r => r.SessionId == sessionId);
        if (row is not null)
        {
            Selected = row;
        }

        _navigation?.NavigateTo<ChatsViewModel>();
    }

    /// <summary>A row's workspace chip: the workspace's detail page.</summary>
    [RelayCommand]
    private void OpenWorkspace(ChatRowViewModel row)
    {
        if (row is { IsWorkspaceEnded: false, WorkspaceId: { } id })
        {
            _workspaces?.Open(id);
        }
    }

    /// <summary>The row turns into its delete question, focus on 刪除.</summary>
    [RelayCommand]
    private void Delete(ChatRowViewModel row)
    {
        if (!row.CanDelete)
        {
            return;
        }

        foreach (var other in Rows.Where(r => r != row))
        {
            other.IsConfirmingDelete = false;
        }

        _confirmingKey = row.Key;
        row.IsConfirmingDelete = true;
    }

    /// <summary>刪除 in the row's question: deletes the chat (a running one is stopped first) or drops the draft.</summary>
    [RelayCommand]
    private async Task ConfirmDeleteAsync(ChatRowViewModel row)
    {
        CancelDelete(row);
        if (row is { CanDelete: true, IsDraft: true })
        {
            _unsent.Drafts.RemoveAll(d => d.Key == row.Key);
            Build(_hub.State);
            Page?.Box.Drop(row.Key);
            OnPropertyChanged(nameof(DraftText));
        }
        else if (row.CanDelete && row.SessionId is { } id)
        {
            await _conversations.DeleteChatAsync(id).ConfigureAwait(true);
            Page?.Box.Drop(row.Key);
        }
    }

    /// <summary>取消 or Esc in the row's question: the row comes back.</summary>
    [RelayCommand]
    private void CancelDelete(ChatRowViewModel row)
    {
        row.IsConfirmingDelete = false;
        if (_confirmingKey == row.Key)
        {
            _confirmingKey = null;
        }
    }

    /// <summary>再試一次 on a failed chat: resumes the same session.</summary>
    [RelayCommand]
    private async Task RetryAsync()
    {
        if (Selected is not { IsFailed: true, SessionId: { } id })
        {
            return;
        }

        try
        {
            await _sessions.RestartAsync(id).ConfigureAwait(true);
        }
        catch (InvalidOperationException)
        {
            // Nothing is left to resume: the row and the conversation still say that it failed.
        }
    }

    /// <summary>不用處理 on a failed chat, next to 再試一次: it no longer waits, the conversation stays (chat-failure-dismiss).</summary>
    [RelayCommand]
    private void DismissFailure()
    {
        if (Selected is { IsFailed: true, SessionId: { } id })
        {
            _hub.Apply(new AgentFailureDismissed(id, _time.GetUtcNow()));
        }
    }

    partial void OnSearchTextChanged(string value) => Build(_hub.State);

    // Opening a conversation shows its chip as seen; leaving an empty draft removes it.
    partial void OnSelectedChanged(ChatRowViewModel? oldValue, ChatRowViewModel? newValue)
    {
        OnPropertyChanged(nameof(DraftText));
        if (_building)
        {
            return;
        }

        if (newValue is { SessionId: { } id } && _newLinks.Remove(id))
        {
            newValue.IsChipNew = false;
        }

        if (oldValue is { IsDraft: true } && newValue?.Key != oldValue.Key
            && _unsent.Drafts.Find(d => d.Key == oldValue.Key) is { IsEmpty: true } left)
        {
            _unsent.Drafts.Remove(left);
            Build(_hub.State);
        }
    }

    // Another repository of the group: its own drafts and selection. Without a group another folder changes neither.
    // Returns the row that was selected there.
    private string? SwitchRepository(HubState state)
    {
        var selected = Selected?.Key;
        if (!_keptUnsent.HasSwitched(state, () => _unsent, out var unsent, out var isLeftKept) || (unsent is null && !isLeftKept))
        {
            return null;
        }

        _unsent.SelectedKey = selected;
        _unsent = unsent ?? new(NewDraftKey());

        // A workspace's row has the key of the same id elsewhere: it must not be taken for the same conversation.
        _built.Clear();
        _building = true;
        try
        {
            Selected = null;
        }
        finally
        {
            _building = false;
        }

        OnPropertyChanged(nameof(DraftText));
        return _unsent.SelectedKey;
    }

    private void Build(HubState state)
    {
        var switchedTo = SwitchRepository(state);
        var looks = Looks(state).OrderByDescending(l => l.At).Select(l => l.Look).ToList();
        IsEmpty = looks.Count == 0;
        looks.InsertRange(0, _unsent.Drafts.Select(DraftLook));

        var rows = looks.Select(RowOf).ToList();
        foreach (var gone in _built.Keys.Except(rows.Select(r => r.Key), StringComparer.Ordinal).ToList())
        {
            _built.Remove(gone);
        }

        var search = SearchText.Trim();
        var shown = rows.Where(r => r.IsDraft || search.Length == 0 || Matches(r.Title, search) || Matches(r.LastReply, search)).ToList();
        // With no conversation at all the empty text says it; "no match" would mislead (no-chats-wins).
        IsNoMatch = !IsEmpty && search.Length > 0 && !shown.Any(r => !r.IsDraft);
        NoMatchText = IsNoMatch ? _localizer.Format("chats.noMatch", search) : string.Empty;

        // The selection stays on its key; a new chat is selected once the hub lists it. Read before the list changes:
        // a list box clears its selection when the selected row leaves it.
        var selectedKey = _unsent.SelectWhenListed is { } pending && rows.Any(r => r.SessionId == pending && r.CanDelete)
            ? ChatKey(pending)
            : Selected?.Key ?? switchedTo;
        if (selectedKey == ChatKey(_unsent.SelectWhenListed))
        {
            _unsent.SelectWhenListed = null;
        }

        _building = true;
        try
        {
            Collections.Sync(Rows, shown);
            Selected = rows.FirstOrDefault(r => r.Key == selectedKey);
        }
        finally
        {
            _building = false;
        }
    }

    // A key is one row object for as long as it is listed; its delete question and chip survive a rebuild.
    private ChatRowViewModel RowOf(ChatRowLook look)
    {
        if (_built.TryGetValue(look.Key, out var row))
        {
            row.Show(look);
        }
        else
        {
            row = new ChatRowViewModel(look) { IsConfirmingDelete = look.Key == _confirmingKey };
            _built[look.Key] = row;
        }

        row.IsChipNew = look.SessionId is { } id && _newLinks.Contains(id) && look.CanDelete;
        return row;
    }

    // The chats not deleted, and every listed workspace whose conversation is not one of them (chat-page-layout).
    private IEnumerable<(ChatRowLook Look, DateTimeOffset At)> Looks(HubState state)
    {
        var chats = state.ShownSessions.Where(s => s is { IsChat: true, HiddenFromChats: false }).ToList();
        foreach (var chat in chats)
        {
            yield return (ChatLook(state, chat), ActivityAt(state, chat));
        }

        foreach (var workspace in state.Workspaces)
        {
            if (WorkspaceSessions.Find(state, workspace.Id) is { } session && !chats.Contains(session))
            {
                yield return (WorkspaceLook(state, workspace, session), ActivityAt(state, session));
            }
        }
    }

    private ChatRowLook ChatLook(HubState state, AgentSessionInfo chat)
    {
        var transcript = state.Transcripts.GetValueOrDefault(chat.SessionId);
        var activity = WorkspaceSessions.ActivityOf(state, chat);
        var running = activity is SessionActivity.Working or SessionActivity.Waiting;
        var readOnly = !running && transcript is { HasConversation: true } && !HasTranscript(transcript.CurrentId ?? chat.SessionId.ToString());
        var (stateKey, stateText) = readOnly ? ("readonly", _localizer.Get("chats.readOnly")) : StateOf(state, chat.SessionId, activity);
        var title = TitleOf(state, chat, _localizer);
        var ended = WorkspaceSessions.IsOfEnded(state, chat);
        string[] note = running ? [_localizer.Get("chats.delete.running"), _localizer.Get("chats.delete.note")] : [_localizer.Get("chats.delete.note")];
        return new ChatRowLook(
            ChatKey(chat.SessionId)!,
            chat.SessionId,
            chat.WorkspaceId,
            title,
            LastReply(transcript),
            stateKey,
            stateText,
            WorkspacesViewModel.Ago(_localizer, _time, ActivityAt(state, chat)),
            ended ? _localizer.Get("chats.workspaceEnded") : chat.WorkspaceId is { } workspace ? Chip(workspace) : null,
            CanDelete: true,
            _localizer.Format("chats.delete.question", title),
            string.Join("\n", note),
            activity == SessionActivity.Waiting,
            IsDraft: false,
            readOnly,
            !readOnly && activity == SessionActivity.Failed)
        {
            WorkspaceChipName = ended ? _localizer.Format("wsDetail.ended", chat.WorkspaceId!) : chat.WorkspaceId,
            IsWorkspaceEnded = ended,
        };
    }

    private ChatRowLook WorkspaceLook(HubState state, WorkspaceInfo workspace, AgentSessionInfo session)
    {
        var activity = WorkspaceSessions.ActivityOf(state, session);
        var (stateKey, stateText) = StateOf(state, session.SessionId, activity);
        return new ChatRowLook(
            "ChatRow-ws-" + workspace.Id,
            session.SessionId,
            workspace.Id,
            workspace.Title,
            LastReply(state.Transcripts.GetValueOrDefault(session.SessionId)),
            stateKey,
            stateText,
            WorkspacesViewModel.Ago(_localizer, _time, ActivityAt(state, session)),
            Chip(workspace.Id),
            CanDelete: false,
            string.Empty,
            string.Empty,
            activity == SessionActivity.Waiting,
            IsDraft: false,
            IsReadOnly: false,
            activity == SessionActivity.Failed)
        {
            WorkspaceChipName = workspace.Id,
        };
    }

    // A draft is titled with its first line, else with its first attachment; one that holds something can be deleted like a chat.
    private ChatRowLook DraftLook(DraftSlot draft)
    {
        var title = FirstLine(draft.Text) ?? draft.Attachment ?? _localizer.Get("chats.new");
        var isKept = !draft.IsEmpty;
        return new ChatRowLook(
            draft.Key,
            null,
            null,
            title,
            null,
            "draft",
            _localizer.Get("chats.draft"),
            string.Empty,
            null,
            CanDelete: isKept,
            isKept ? _localizer.Format("chats.delete.question", title) : string.Empty,
            isKept ? _localizer.Get(draft.Attachment is null ? "chats.delete.draftNote" : "chats.delete.draftNoteWithAttachments") : string.Empty,
            IsWaiting: false,
            IsDraft: true,
            IsReadOnly: false,
            IsFailed: false);
    }

    // A waiting chat says what it waits for: 等你允許, or 等你回答 for an AskUserQuestion card.
    private (string Key, string Text) StateOf(HubState state, Guid sessionId, SessionActivity activity) =>
        activity == SessionActivity.Waiting
            ? ("waiting", _localizer.Get(ChatPanelViewModel.AsksQuestions(state, sessionId) ? "chats.waitingAnswer" : "chats.waiting"))
            : ChatPanelViewModel.StateOf(activity, _localizer);

    private bool HasTranscript(string id)
    {
        if (!_transcriptKnown.TryGetValue(id, out var exists))
        {
            exists = _transcripts.Exists(id);
            _transcriptKnown[id] = exists;
        }

        return exists;
    }

    /// <summary>
    /// A chat's title: the first line of its first sent message (of the request, for a new task's chat), else its first
    /// attachment, else its session's name.
    /// </summary>
    internal static string TitleOf(HubState state, AgentSessionInfo chat, Localizer localizer) => SentMessage.TitleOf(state, chat, localizer) ?? chat.Name;

    private static string? ChatKey(Guid? sessionId) => sessionId is { } id ? "ChatRow-" + id.ToString("D") : null;

    // A prompt waiting for an answer does not move its row (chat-page-layout): only the conversation's own lines do.
    private static DateTimeOffset ActivityAt(HubState state, AgentSessionInfo session) =>
        state.Transcripts.GetValueOrDefault(session.SessionId)?.Entries.LastOrDefault(e => e is not PermissionEntry)?.At ?? session.At;

    private static string? LastReply(Transcript? transcript) =>
        FirstLine(transcript?.Entries.OfType<AgentMessage>().LastOrDefault()?.Text);

    private static string? FirstLine(string? text)
    {
        var line = text?.Split('\n', 2)[0].TrimEnd('\r').Trim();
        return string.IsNullOrEmpty(line) ? null : line;
    }

    // The workspace id without its date: 20261216-type-filter shows as type-filter.
    private static string Chip(string workspaceId) =>
        workspaceId.Length > 9 && workspaceId[8] == '-' && workspaceId[..8].All(char.IsAsciiDigit) ? workspaceId[9..] : workspaceId;

    private static bool Matches(string? text, string search) => text?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;

    // What is unsent in one repository; the drafts newest first.
    private sealed class UnsentChats(string nextKey)
    {
        public List<DraftSlot> Drafts { get; } = [];

        // The key the next draft gets, and what the prompt holds under it while nothing is selected.
        public string NextKey { get; set; } = nextKey;

        public string PendingText { get; set; } = string.Empty;

        public string? PendingAttachment { get; set; }

        // The chat that starts from a draft: selected once the hub lists it.
        public Guid? SelectWhenListed { get; set; }

        // The selected row when the developer left the repository.
        public string? SelectedKey { get; set; }
    }

    // One unsent new-chat draft: its row's key and what its prompt holds.
    private sealed class DraftSlot(string key)
    {
        public string Key { get; } = key;

        public string Text { get; set; } = string.Empty;

        // The name of the first attachment; null without one.
        public string? Attachment { get; set; }

        public bool IsEmpty => string.IsNullOrWhiteSpace(Text) && Attachment is null;
    }
}

/// <summary>
/// One row of the 對話 page: a chat (<c>ChatRow-{sessionId}</c>), a workspace conversation (<c>ChatRow-ws-{workspaceId}</c>)
/// or a new-chat draft (<c>ChatRow-draft</c>, <c>ChatRow-draft-2</c>, ...). <see cref="StateKey"/> is working, waiting, idle, failed, readonly or draft.
/// One object per key: a rebuild changes what it shows (<see cref="Show"/>), never which object it is.
/// </summary>
public sealed partial class ChatRowViewModel : ObservableObject
{
    private ChatRowLook _look;

    internal ChatRowViewModel(ChatRowLook look) => _look = look;

    /// <summary>What identifies the row across rebuilds: the same as <see cref="AutomationId"/>.</summary>
    public string Key => _look.Key;

    public string AutomationId => _look.Key;

    /// <summary>The key without <c>ChatRow-</c>: the suffix of the row's chip, delete and question AutomationIds.</summary>
    public string Id => Key["ChatRow-".Length..];

    /// <summary>The chat's or workspace conversation's session; null for the draft.</summary>
    public Guid? SessionId => _look.SessionId;

    /// <summary>The workspace the row's session belongs to (its chip and the 已開工作區 card); null when none.</summary>
    public string? WorkspaceId => _look.WorkspaceId;

    /// <summary>The first line of the first sent message; the workspace's title for a workspace conversation.</summary>
    public string Title => _look.Title;

    /// <summary>The first line of the last assistant text; null before one.</summary>
    public string? LastReply => _look.LastReply;

    public string StateKey => _look.StateKey;

    public string StateText => _look.StateText;

    public string TimeText => _look.TimeText;

    /// <summary>
    /// The chip naming the workspace a chat opened, or of a workspace conversation; 已結束 once that has ended; null when none.
    /// </summary>
    public string? WorkspaceChip => _look.WorkspaceChip;

    /// <summary>True when the workspace has ended: the chip says so and opens nothing (chat-of-deleted-workspace).</summary>
    public bool IsWorkspaceEnded => _look.IsWorkspaceEnded;

    /// <summary>The chip's tooltip and name for UI Automation: the whole workspace id, and that it ended when it has.</summary>
    public string? WorkspaceChipName => _look.WorkspaceChipName;

    /// <summary>True (green) until the conversation of a newly linked chat is opened.</summary>
    [ObservableProperty]
    private bool _isChipNew;

    /// <summary>False for a workspace conversation and an empty draft.</summary>
    public bool CanDelete => _look.CanDelete;

    /// <summary>True while the row shows its delete question.</summary>
    [ObservableProperty]
    private bool _isConfirmingDelete;

    /// <summary>刪除「title」？</summary>
    public string DeleteQuestion => _look.DeleteQuestion;

    /// <summary>The lines under the question: it cannot be undone, and for a running chat that it is stopped first.</summary>
    public string DeleteNote => _look.DeleteNote;

    /// <summary>A permission waits: orange left line, bold title, 等你允許.</summary>
    public bool IsWaiting => _look.IsWaiting;

    public bool IsDraft => _look.IsDraft;

    /// <summary>Claude Code removed the transcript: the conversation can be read, not continued.</summary>
    public bool IsReadOnly => _look.IsReadOnly;

    public bool IsFailed => _look.IsFailed;

    /// <summary>Shows the row's new look; every binding to the row reads it again.</summary>
    internal void Show(ChatRowLook look)
    {
        if (look == _look)
        {
            return;
        }

        _look = look;
        OnPropertyChanged(string.Empty);
    }

    // UI Automation names the list item after it.
    public override string ToString() => Title;
}

/// <summary>What one row of the 對話 page shows; a rebuild that brings an equal look changes nothing.</summary>
internal sealed record ChatRowLook(
    string Key,
    Guid? SessionId,
    string? WorkspaceId,
    string Title,
    string? LastReply,
    string StateKey,
    string StateText,
    string TimeText,
    string? WorkspaceChip,
    bool CanDelete,
    string DeleteQuestion,
    string DeleteNote,
    bool IsWaiting,
    bool IsDraft,
    bool IsReadOnly,
    bool IsFailed)
{
    public string? WorkspaceChipName { get; init; }

    public bool IsWorkspaceEnded { get; init; }
}
