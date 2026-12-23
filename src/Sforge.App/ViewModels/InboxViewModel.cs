using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The inbox (screen C, APP-15): what needs the developer, most urgent first, in the sections agent 停下來了, 要你決定,
/// 要你驗收 and 可以收尾. Items come from <see cref="InboxBuilder"/> over the hub snapshot; this ViewModel adds texts and
/// commands. A singleton that subscribes to the hub once, like the workspace list.
/// </summary>
/// <remarks>
/// Every hub change derives the items again, but an item that is still there keeps its ViewModel (by key), and the
/// sections and their lists are updated in place: an open reason box, a typed answer, or the keyboard focus survive
/// the next list refresh, and typing an answer (one draft change per key) does not rebuild the page.
/// </remarks>
public sealed partial class InboxViewModel : ObservableObject
{
    private readonly ForgeHub _hub;
    private readonly IAgentSessions _sessions;
    private readonly IWorkspaceCloser _closer;
    private readonly INotificationService _notifications;
    private readonly IFolderOpener _folders;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly IChatPanel? _chat;
    private readonly IConversations? _conversations;
    private readonly IChatsPage? _chats;
    private readonly IReviewStore? _reviews;
    private readonly ISpecThreadOpener? _threads;
    private readonly IReviewStopOpener? _stops;
    private readonly ILinkOpener? _links;

    private readonly Dictionary<InboxSectionKey, InboxSectionViewModel> _sections = [];

    // The shown items by repository and key: the workspaces of two repositories may have one id, and an open confirmation
    // or a running send waits in its own repository.
    private readonly Dictionary<string, Dictionary<string, InboxItemViewModel>> _itemsOf = new(RepositoryPaths.Comparer);
    private Dictionary<string, InboxItemViewModel> _items = new(StringComparer.Ordinal);

    // The repository whose first full read has ended; until then the page shows 正在讀取….
    private string? _readRepository;

    // The item to show once the inbox has it (ShowItem).
    private (RepositoryHome Home, InboxSectionKey Section, string? WorkspaceId, Guid? SessionId)? _wanted;

    public InboxViewModel(
        ForgeHub hub,
        IAgentSessions sessions,
        IWorkspaceCloser closer,
        IClipboardService clipboard,
        INotificationService notifications,
        IFolderOpener folders,
        Localizer localizer,
        TimeProvider time,
        IChatPanel? chat = null,
        IConversations? conversations = null,
        IChatsPage? chats = null,
        IReviewStore? reviews = null,
        ISpecThreadOpener? threads = null,
        IReviewStopOpener? stops = null,
        ILinkOpener? links = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        _hub = hub;
        _sessions = sessions;
        _closer = closer;
        _notifications = notifications;
        _folders = folders;
        _localizer = localizer;
        _time = time;
        _chat = chat;
        _conversations = conversations;
        _chats = chats;
        _reviews = reviews;
        _threads = threads;
        _stops = stops;
        _links = links;
        Title = localizer.Get("nav.inbox");
        Lead = localizer.Get("inbox.lead");
        LoadingText = localizer.Get("inbox.loading");
        EmptyText = localizer.Get("inbox.empty");
        OpenChatText = localizer.Get("wsSummary.now.showChat");

        // Relative times are recomputed on every hub change, like the workspace list's.
        // No item comes from a conversation's own inputs (many a second while an agent writes).
        hub.Changed += (_, e) =>
        {
            if (!e.IsConversationOnly)
            {
                Build(e.State);
            }
        };
        Build(hub.State);
    }

    /// <summary>收件匣.</summary>
    public string Title { get; }

    /// <summary>要你處理的事，最急的在最上面。處理完就會消失。</summary>
    public string Lead { get; }

    /// <summary>正在讀取…</summary>
    public string LoadingText { get; }

    /// <summary>沒有要你處理的事。agent 有需要時會出現在這裡。</summary>
    public string EmptyText { get; }

    /// <summary>看對話: the tooltip of an item's workspace title.</summary>
    public string OpenChatText { get; }

    /// <summary>The sections that have items, in the order stops, decide, verify, close.</summary>
    public ObservableCollection<InboxSectionViewModel> Sections { get; } = [];

    /// <summary>True while the repository is open but the first full read has not ended (no section shows).</summary>
    [ObservableProperty]
    private bool _isLoading;

    /// <summary>True when everything is read and nothing waits.</summary>
    [ObservableProperty]
    private bool _isEmpty;

    /// <summary>The item the View brings into view and focuses (a row of 總覽); see <see cref="TakeItemToShow"/>.</summary>
    [ObservableProperty]
    private InboxItemViewModel? _itemToShow;

    /// <summary>Shows this item of the page, as soon as the inbox is read; an item that is gone by then shows the page only.</summary>
    /// <param name="sessionId">Names the item when it has no workspace.</param>
    public void ShowItem(InboxSectionKey section, string? workspaceId, Guid? sessionId)
    {
        _wanted = (RepositoryHome.Of(_hub), section, workspaceId, sessionId);
        ItemToShow = null;
        ShowWanted();
    }

    /// <summary>The item to show, once: the View moves the focus a single time.</summary>
    public InboxItemViewModel? TakeItemToShow()
    {
        var item = ItemToShow;
        ItemToShow = null;
        return item;
    }

    private void ShowWanted()
    {
        if (_wanted is not { } wanted || IsLoading)
        {
            return;
        }

        _wanted = null;
        if (!wanted.Home.IsCurrent)
        {
            return;
        }

        ItemToShow = _sections.GetValueOrDefault(wanted.Section) is { } section && Sections.Contains(section)
            ? section.Items.FirstOrDefault(i => wanted.WorkspaceId is not null ? i.WorkspaceId == wanted.WorkspaceId : i.ChatSessionId == wanted.SessionId)
            : null;
    }

    private void Build(HubState state)
    {
        var inbox = InboxBuilder.Build(state);
        if (inbox.IsReady)
        {
            _readRepository = state.RepositoryPath;
        }

        // A workspace that appears later is read on its own: the page keeps showing what it has meanwhile.
        var read = state.RepositoryPath is not null
            && RepositoryPaths.Same(_readRepository, state.RepositoryPath);
        IsLoading = state.RepositoryPath is not null && !read;
        foreach (var gone in _itemsOf.Keys.Where(r => state.In(r) is null).ToList())
        {
            _itemsOf.Remove(gone);
        }

        _items = state.RepositoryPath is { } shown && _itemsOf.TryGetValue(shown, out var kept) ? kept : new(StringComparer.Ordinal);
        if (!read)
        {
            Collections.Sync(Sections, []);
            IsEmpty = false;
            return;
        }

        var workspaces = new Dictionary<string, WorkspaceInfo>(StringComparer.Ordinal);
        foreach (var workspace in state.Workspaces)
        {
            workspaces.TryAdd(workspace.Id, workspace);
        }

        var next = new Dictionary<string, InboxItemViewModel>(StringComparer.Ordinal);
        var sections = new List<InboxSectionViewModel>();
        foreach (var section in inbox.Sections)
        {
            if (!_sections.TryGetValue(section.Key, out var page))
            {
                var key = section.Key.ToString().ToLowerInvariant();
                page = new InboxSectionViewModel(key, _localizer.Get("inbox.section." + key));
                _sections[section.Key] = page;
            }

            page.Count = section.Count;
            Collections.Sync(page.Items, [.. section.Items.Select(item => Item(item, state, workspaces, next))]);
            sections.Add(page);
        }

        _itemsOf[state.RepositoryPath!] = next;
        Collections.Sync(Sections, sections);
        IsEmpty = Sections.Count == 0;
        ShowWanted();
    }

    // The ViewModel of one item: the one already shown under the same key, or a new one; then its live texts.
    private InboxItemViewModel Item(InboxItem item, HubState state, Dictionary<string, WorkspaceInfo> workspaces, Dictionary<string, InboxItemViewModel> next)
    {
        var workspace = item.WorkspaceId is { } id ? workspaces.GetValueOrDefault(id) : null;
        var home = new RepositoryHome(_hub, state.RepositoryPath);
        InboxItemViewModel view;
        string? time;
        switch (item)
        {
            case PermissionItem { Permission.Ask.Questions: not null } question:
                // ask-no-permission: an AskUserQuestion prompt is a question item, never a permission item.
                view = Reuse(home, next, "question:" + question.Permission.Ask.RequestId, () => new QuestionItemViewModel(question, _sessions, _localizer, QuestionPlace.Inbox, null, _links));
                time = Ago(question.Permission.At);
                break;
            case PermissionItem permission:
                view = Reuse(home, next, "permission:" + permission.Permission.Ask.RequestId, () => new PermissionItemViewModel(permission, _sessions, _localizer));
                time = Ago(permission.Permission.At);
                break;
            case FailedSessionItem failed:
                // A session that fails again after a restart is a new item (new exit code and log).
                view = Reuse(home, next, $"failed:{failed.Session.SessionId}:{failed.Session.At.UtcTicks}", () => new FailedItemViewModel(failed.Session, _hub, _sessions, _notifications, _localizer, _time));
                time = Ago(failed.Session.At);
                break;
            case TerminalWaitItem terminal:
                view = Reuse(home, next, "terminal:" + terminal.Workspace.Id, () => new TerminalItemViewModel(terminal.Workspace, _folders, _localizer));
                time = terminal.At is { } updated ? _localizer.Format("workspaces.updated", Ago(updated)) : null;
                break;
            case ReviewStopItem stop:
                // The next round of a stop is a new item. The mockup and the spec may both wait in one workspace.
                var isSecond = next.Values.Any(v => v is ReviewStopItemViewModel && v.WorkspaceId == stop.Workspace.Id);
                var review = (ReviewStopItemViewModel)Reuse(home, next, $"review:{stop.Workspace.Id}:{stop.Stop.Id}:{stop.Stop.Round}", () => new ReviewStopItemViewModel(stop.Workspace.Id, _stops, _localizer));
                review.Update(stop, isSecond);
                view = review;
                time = ReviewStopTexts.RequestedAt(stop.Stop) is { } requested ? Ago(requested) : null;
                break;
            case DecisionGroupItem group:
                var cards = (DecisionGroupViewModel)Reuse(home, next, "decide:" + group.Workspace.Id, () => new DecisionGroupViewModel(group.Workspace.Id, _hub, _conversations, _folders, _notifications, _localizer, _time));
                cards.Update(state, group.Workspace, group.Cards);
                ShowSources(cards, group.Workspace);
                view = cards;
                time = null;
                break;
            case VerifyItem verify:
                view = Reuse(home, next, $"verify:{verify.Workspace.Id}:{string.Join('\n', verify.ManualCaseIds)}", () => new VerifyItemViewModel(verify.Workspace.Id, verify.ManualCaseIds, _localizer));
                time = WorkspaceTime(verify.Workspace);
                break;
            case CloseItem close:
                view = Reuse(home, next, $"close:{close.Workspace.Id}:{close.BaseBranch}", () => new CloseItemViewModel(close.Workspace, close.BaseBranch, _closer, _notifications, _localizer));
                time = WorkspaceTime(close.Workspace);
                break;
            default:
                throw new ArgumentException($"The inbox does not know the item {item.GetType().Name}.", nameof(item));
        }

        // A chat without a workspace links to its conversation on the 對話 page, under the chat's title.
        var chat = workspace is null ? ChatOf(item, state) : null;
        view.ChatSessionId = chat?.SessionId;
        view.WorkspaceTitle = chat is not null ? ChatsViewModel.TitleOf(state, chat) : workspace?.Title;
        view.TimeText = time;
        return view;
    }

    // inbox-source: a card from a line comment names the comment and its line, and opens its thread on the 規格 tab.
    // The review file is read only when a card has a comment.
    private void ShowSources(DecisionGroupViewModel group, WorkspaceInfo workspace)
    {
        ReviewFile? review = null;
        foreach (var card in group.Cards)
        {
            if (card.CommentId is not { } comment)
            {
                card.SetSource(null, null, null);
                continue;
            }

            review ??= _reviews?.Load(workspace.Path) ?? ReviewFile.Empty;
            var anchor = review.Comments.FirstOrDefault(c => string.Equals(c.Id, comment, StringComparison.Ordinal))?.Anchor;
            card.SetSource(
                SpecReviewViewModel.SourceText(_localizer, "inbox.card.source", comment, anchor),
                "InboxCardSource-" + card.Key,
                () => _threads?.OpenThread(workspace.Id, comment));
        }
    }

    private InboxItemViewModel Reuse(RepositoryHome home, Dictionary<string, InboxItemViewModel> next, string key, Func<InboxItemViewModel> create)
    {
        var view = _items.GetValueOrDefault(key) ?? create();
        view.Home = home;
        view.Chat = _chat;
        view.Chats = _chats;
        next[key] = view;
        return view;
    }

    private static AgentSessionInfo? ChatOf(InboxItem item, HubState state)
    {
        var session = item switch
        {
            PermissionItem permission => state.Sessions.FirstOrDefault(s => s.SessionId == permission.Permission.Ask.SessionId),
            FailedSessionItem failed => failed.Session,
            _ => null,
        };
        return session is { IsChat: true, WorkspaceId: null } ? session : null;
    }

    private string? WorkspaceTime(WorkspaceInfo workspace) => workspace.ActivityUpdatedAt is { } updated ? Ago(updated) : null;

    private string Ago(DateTimeOffset at) => WorkspacesViewModel.Ago(_localizer, _time, at);
}

/// <summary>Updates an observable list in place to a new order of the same or new items, so shown items keep their controls.</summary>
internal static class Collections
{
    public static void Sync<T>(ObservableCollection<T> target, IReadOnlyList<T> wanted)
        where T : class
    {
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], wanted[i]))
            {
                continue;
            }

            var at = target.IndexOf(wanted[i]);
            if (at >= 0)
            {
                target.Move(at, i);
            }
            else
            {
                target.Insert(i, wanted[i]);
            }
        }
    }
}

/// <summary>
/// One section of the inbox: <see cref="Key"/> is stops, decide, verify, or close; <see cref="Count"/> counts each
/// decision card and every other item once.
/// </summary>
public sealed partial class InboxSectionViewModel(string key, string title) : ObservableObject
{
    public string Key { get; } = key;

    public string Title { get; } = title;

    [ObservableProperty]
    private int _count;

    public ObservableCollection<InboxItemViewModel> Items { get; } = [];
}

/// <summary>An item of the inbox; <see cref="WorkspaceTitle"/> is also the button that shows the workspace's conversation.</summary>
public abstract partial class InboxItemViewModel : ObservableObject
{
    public string? WorkspaceId { get; init; }

    /// <summary>The repository of the item's workspace or chat; null: the current one.</summary>
    internal RepositoryHome? Home { get; set; }

    /// <summary>The panel that shows the conversations; null where there is none.</summary>
    internal IChatPanel? Chat { get; set; }

    /// <summary>The 對話 page, which shows a chat that has no workspace; null where there is none.</summary>
    internal IChatsPage? Chats { get; set; }

    /// <summary>The chat of an item that has no workspace: its title links to the chat on the 對話 page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChatLinkId))]
    private Guid? _chatSessionId;

    /// <summary>The id part of the link's AutomationId: the workspace id, or the chat's session id.</summary>
    public string? ChatLinkId => WorkspaceId ?? ChatSessionId?.ToString("D");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string? _workspaceTitle;

    /// <summary>"最後更新 …" or the item's own time; null when there is none.</summary>
    [ObservableProperty]
    private string? _timeText;

    /// <summary>The item's workspace name: shows that workspace's conversation in the panel (panel-scope).</summary>
    [RelayCommand]
    private void OpenChat() => ShowChat(ChatFocus.None);

    private protected void ShowChat(ChatFocus focus)
    {
        // The link of a message that was shown before the developer went to another repository: the conversation is not there.
        if (Home is { IsCurrent: false })
        {
            return;
        }

        if (WorkspaceId is { } id)
        {
            // open-chat-on-chats: the side panel is hidden on the 對話 page, so the page selects the row there.
            if (Chats is { IsShown: true } page && page.ShowWorkspace(id))
            {
                return;
            }

            Chat?.Show(id, focus);
        }
        else if (ChatSessionId is { } session)
        {
            Chats?.Show(session);
        }
    }

    /// <summary>The item's kind line, such as 等你允許 or 執行失敗.</summary>
    public abstract string Heading { get; }

    /// <summary>What a screen reader reads for the item: its kind line and the workspace.</summary>
    public string AccessibleName =>
        string.IsNullOrEmpty(WorkspaceTitle) ? Heading : Heading + " · " + WorkspaceTitle;
}

/// <summary>
/// A permission prompt of an app session. Risky: warning style, 仍要允許一次 then 拒絕… with deny the default; Normal:
/// 拒絕… then (這段 session 都允許 &lt;rule&gt; when the prompt offers a rule) 允許一次, with allow once the default (the
/// default button is the last one).
/// </summary>
public sealed partial class PermissionItemViewModel : InboxItemViewModel
{
    /// <inheritdoc />
    public override string Heading => KindText;

    private readonly IAgentSessions _sessions;

    // The rule 這段 session 都允許 adds; null when the prompt offers allow once only.
    private readonly SessionRule? _sessionRule;

    public PermissionItemViewModel(PermissionItem item, IAgentSessions sessions, Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(localizer);
        _sessions = sessions;
        var ask = item.Permission.Ask;
        var card = ConversationText.Permission(ask, localizer);
        WorkspaceId = item.WorkspaceId;
        RequestId = card.RequestId;
        KindText = card.KindText;
        IsWarning = card.IsRisky;
        ToolText = card.ToolText;
        CommandText = card.CommandText;
        ReasonText = card.ReasonText;
        AllowLabel = card.AllowLabel;
        AllowSessionLabel = card.AllowSessionLabel;
        SessionRuleText = card.SessionRuleText;
        AllowSessionPrefix = AllowSessionLabel is { } label && SessionRuleText is { } rule && label.EndsWith(rule, StringComparison.Ordinal)
            ? label[..^rule.Length].TrimEnd()
            : AllowSessionLabel;
        _sessionRule = card.SessionRuleText is null ? null : ask.SessionRule;
        DenyLabel = localizer.Get("inbox.permission.deny");
        IsAllowDefault = !card.IsDenyDefault;
        IsDenyDefault = card.IsDenyDefault;
        DenyPlaceholder = localizer.Get("inbox.permission.denyPlaceholder");
        DenyCancelLabel = localizer.Get("inbox.permission.denyCancel");
        DenyConfirmLabel = localizer.Get("inbox.permission.denyConfirm");
    }

    public string RequestId { get; }

    /// <summary>"有風險的指令，等你允許" or "等你允許".</summary>
    public string KindText { get; }

    public bool IsWarning { get; }

    /// <summary>"agent 想執行 Bash：".</summary>
    public string ToolText { get; }

    /// <summary>The command of a Bash or PowerShell call; otherwise the tool's input.</summary>
    public string CommandText { get; }

    /// <summary>"sforge guard：&lt;reason&gt;", or null when guard gave none.</summary>
    public string? ReasonText { get; }

    public string AllowLabel { get; }

    /// <summary>
    /// "這段 session 都允許 &lt;rule&gt;" (allow-for-session): the full text for the tooltip and the accessible name; null
    /// when the prompt offers allow once only (Risky, PowerShell, or no rule).
    /// </summary>
    public string? AllowSessionLabel { get; }

    /// <summary>The rule alone, as the button shows it in monospace; null with <see cref="AllowSessionLabel"/>.</summary>
    public string? SessionRuleText { get; }

    /// <summary>The button's text before the rule (這段 session 都允許); null with <see cref="AllowSessionLabel"/>.</summary>
    public string? AllowSessionPrefix { get; }

    public string DenyLabel { get; }

    public bool IsAllowDefault { get; }

    public bool IsDenyDefault { get; }

    public string DenyPlaceholder { get; }

    public string DenyCancelLabel { get; }

    public string DenyConfirmLabel { get; }

    /// <summary>True while the reason box of 拒絕… is open.</summary>
    [ObservableProperty]
    private bool _isDenying;

    [ObservableProperty]
    private string _denyReason = string.Empty;

    // The item leaves once the hub resolves the request (AnswerPermission resolves it, answered or already gone).
    [RelayCommand]
    private void Allow() => _sessions.AnswerPermission(RequestId, PermissionAnswer.AllowOnce);

    // allow-for-session: allows and adds the prompt's rule for the rest of the session.
    [RelayCommand]
    private void AllowForSession()
    {
        if (_sessionRule is { } rule)
        {
            _sessions.AnswerPermission(RequestId, PermissionAnswer.AllowForSession(rule));
        }
    }

    [RelayCommand]
    private void Deny() => IsDenying = true;

    [RelayCommand]
    private void DenyConfirm()
    {
        IsDenying = false;
        _sessions.AnswerPermission(RequestId, PermissionAnswer.Deny(string.IsNullOrWhiteSpace(DenyReason) ? null : DenyReason.Trim()));
    }

    [RelayCommand]
    private void DenyCancel() => IsDenying = false;
}

/// <summary>
/// An app session that ended on its own: 看記錄 shows its conversation, which ends with its stderr tail; 不用處理 deals
/// with it without running the agent; 重新啟動 agent resumes it.
/// </summary>
public sealed partial class FailedItemViewModel : InboxItemViewModel
{
    /// <inheritdoc />
    public override string Heading => TitleText;

    private readonly ForgeHub _hub;
    private readonly IAgentSessions _sessions;
    private readonly INotificationService _notifications;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    public FailedItemViewModel(AgentSessionInfo session, ForgeHub hub, IAgentSessions sessions, INotificationService notifications, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(localizer);
        _hub = hub;
        _sessions = sessions;
        _notifications = notifications;
        _localizer = localizer;
        _time = time;
        WorkspaceId = session.WorkspaceId;
        SessionId = session.SessionId;
        TitleText = localizer.Get("inbox.failed.title");
        DetailText = localizer.Format("inbox.failed.detail", session.ExitCode ?? 0);
        LogLabel = localizer.Get("inbox.failed.log");
        DismissLabel = localizer.Get("inbox.failed.dismiss");
        RestartLabel = localizer.Get("inbox.failed.restart");
        LogText = session.StdErrTail;
    }

    public Guid SessionId { get; }

    /// <summary>執行失敗.</summary>
    public string TitleText { get; }

    /// <summary>"agent 的工作階段意外結束（exit code N）。"</summary>
    public string DetailText { get; }

    public bool IsWarning => true;

    public string LogLabel { get; }

    /// <summary>不用處理.</summary>
    public string DismissLabel { get; }

    public string RestartLabel { get; }

    public bool IsRestartDefault => true;

    /// <summary>The stderr tail the session ended with.</summary>
    public string? LogText { get; }

    /// <summary>看記錄: the conversation in the panel, at its end (entry-points decision).</summary>
    [RelayCommand]
    private void ShowLog() => ShowChat(ChatFocus.End);

    /// <summary>不用處理: the item leaves, and the conversation stays (failure-handled decision).</summary>
    [RelayCommand]
    private void Dismiss() => _hub.Apply(new AgentFailureDismissed(SessionId, _time.GetUtcNow()));

    // The item leaves once the hub sees the session running again.
    [RelayCommand]
    private async Task RestartAsync()
    {
        try
        {
            await _sessions.RestartAsync(SessionId).ConfigureAwait(true);
        }
        catch (InvalidOperationException ex)
        {
            _notifications.Show(_localizer.Format("inbox.failed.restartError", ex.Message));
        }
    }
}

/// <summary>A workspace waiting in a terminal session; 開啟工作區資料夾 opens its worktree in File Explorer.</summary>
public sealed partial class TerminalItemViewModel : InboxItemViewModel
{
    /// <inheritdoc />
    public override string Heading => TitleText;

    private readonly IFolderOpener _folders;
    private readonly string _path;

    public TerminalItemViewModel(WorkspaceInfo workspace, IFolderOpener folders, Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(localizer);
        _folders = folders;
        _path = workspace.Path;
        WorkspaceId = workspace.Id;
        TitleText = localizer.Get("inbox.terminal.title");
        Text = localizer.Get("inbox.terminal.text");
        OpenFolderLabel = localizer.Get("inbox.terminal.openFolder");
    }

    /// <summary>agent 在終端機等你.</summary>
    public string TitleText { get; }

    public string Text { get; }

    public string OpenFolderLabel { get; }

    [RelayCommand]
    private void OpenFolder() => _folders.Open(_path);
}

/// <summary>A review stop that waits for the developer (stop-in-inbox decision); 開啟 shows the tab where it is answered.</summary>
public sealed partial class ReviewStopItemViewModel : InboxItemViewModel
{
    /// <inheritdoc />
    public override string Heading => TitleText;

    private readonly IReviewStopOpener? _opener;
    private readonly Localizer _localizer;
    private ReviewStopKind _kind;

    public ReviewStopItemViewModel(string workspaceId, IReviewStopOpener? opener, Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _opener = opener;
        _localizer = localizer;
        WorkspaceId = workspaceId;
        _automationKey = workspaceId;
        OpenLabel = localizer.Get("workspaces.open");
    }

    /// <summary>What waits, in the words of the detail page's banner.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _titleText = string.Empty;

    /// <summary>The suffix of the item's AutomationIds: the workspace id, with "-2" on the second stop of one workspace.</summary>
    [ObservableProperty]
    private string _automationKey;

    /// <summary>開啟.</summary>
    public string OpenLabel { get; }

    /// <summary>Takes the stop from a new snapshot: how many items a spec-mid stop asks about changes with the req.</summary>
    internal void Update(ReviewStopItem item, bool isSecond)
    {
        _kind = item.Stop.Kind;
        TitleText = ReviewStopTexts.Sentence(_localizer, item.Stop, item.LowConfidenceCount);
        AutomationKey = isSecond ? WorkspaceId + "-2" : WorkspaceId!;
    }

    [RelayCommand]
    private void Open()
    {
        // Another repository may have a workspace of this id.
        if (Home is not { IsCurrent: false })
        {
            _opener?.OpenStop(WorkspaceId!, _kind);
        }
    }
}

/// <summary>
/// The decision cards of one workspace: with an app session they are answered and sent to the app's agent as one
/// message (send-to-app-agent); without one they are read-only (answerable-rule, read-only-card).
/// </summary>
public sealed partial class DecisionGroupViewModel : InboxItemViewModel
{
    /// <inheritdoc />
    public override string Heading => CountText;

    private readonly ForgeHub _hub;
    private readonly IConversations? _conversations;
    private readonly IFolderOpener _folders;
    private readonly INotificationService? _notifications;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    private string? _path;
    private SentAnswers? _sent;
    private bool _isSending;

    public DecisionGroupViewModel(string workspaceId, ForgeHub hub, IConversations? conversations, IFolderOpener folders, INotificationService? notifications, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _hub = hub;
        _conversations = conversations;
        _folders = folders;
        _notifications = notifications;
        _localizer = localizer;
        _time = time;
        WorkspaceId = workspaceId;
        _confirmText = OtherAgentTexts.Question(localizer, OtherAgent.Terminal);
        ConfirmSendLabel = localizer.Get("inbox.confirm.send");
        ConfirmCancelLabel = localizer.Get("chat.confirm.no");
        OpenFolderLabel = localizer.Get("inbox.terminal.openFolder");
    }

    /// <summary>The workspace's phase, shown as a chip.</summary>
    [ObservableProperty]
    private string _phaseText = string.Empty;

    /// <summary>"N 題等你決定"; it is also the group's heading, so the accessible name follows it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _countText = string.Empty;

    public ObservableCollection<DecisionCardViewModel> Cards { get; } = [];

    /// <summary>The cards with an answer that counts (an option, or 其他 with text).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private int _answeredCount;

    /// <summary>True when the app has a session of its own in the workspace (answerable-rule).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    [NotifyPropertyChangedFor(nameof(ShowsActions))]
    private bool _isAnswerable;

    /// <summary>
    /// False on the 規格 tab: the picked answers go with 送出 review there, so the group shows no send of its own
    /// (open-cards-in-review). The inbox keeps it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsActions))]
    private bool _showsSend = true;

    /// <summary>True when the send row (送出回答, 已送出, the confirmation) shows.</summary>
    public bool ShowsActions => IsAnswerable && ShowsSend;

    /// <summary>"送出回答（n）", or "送出中…" while a send runs.</summary>
    [ObservableProperty]
    private string _sendLabel = string.Empty;

    /// <summary>"已送出 HH:mm" (or "已送出 M/d HH:mm" on another day) after a send; null before one.</summary>
    [ObservableProperty]
    private string? _sentText;

    /// <summary>"無法送出：…" after a failed send, until the next send; null otherwise.</summary>
    [ObservableProperty]
    private string? _sendErrorText;

    /// <summary>True while the confirmation beside another agent is shown in place of the send button.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _isConfirming;

    /// <summary>The composer's question, which names whose agent works there already.</summary>
    [ObservableProperty]
    private string _confirmText;

    /// <summary>仍要送出.</summary>
    public string ConfirmSendLabel { get; }

    /// <summary>取消.</summary>
    public string ConfirmCancelLabel { get; }

    /// <summary>The read-only hint (answer in the terminal); null when the cards can be answered.</summary>
    [ObservableProperty]
    private string? _readOnlyText;

    /// <summary>開啟工作區資料夾.</summary>
    public string OpenFolderLabel { get; }

    /// <summary>
    /// Takes the workspace's cards, draft and app session from a new snapshot; a card whose entry is unchanged stays.
    /// An entry whose after: names another entry of <paramref name="open"/> is a locked card (the inbox passes none).
    /// </summary>
    internal void Update(HubState state, WorkspaceInfo workspace, IReadOnlyList<OpenView> open)
    {
        Home = new RepositoryHome(_hub, state.RepositoryPath);
        _path = workspace.Path;
        var draft = state.Drafts.GetValueOrDefault(workspace.Id);
        _sent = draft?.Sent;
        IsAnswerable = WorkspaceSessions.Find(state, workspace.Id) is not null;
        ReadOnlyText = IsAnswerable ? null : _localizer.Get("inbox.readOnly.text");
        PhaseText = workspace.Phase;
        var cards = open
            .Select(entry => Cards.FirstOrDefault(c => c.Shows(entry)) ?? new DecisionCardViewModel(workspace.Id, entry, _localizer, SetAnswer))
            .ToList();
        Collections.Sync(Cards, cards);
        foreach (var (card, entry) in cards.Zip(open))
        {
            var waitsFor = WorkspaceAttention.WaitsFor(entry, open);
            card.IsLocked = waitsFor is not null;
            card.LockedText = waitsFor is null ? null : _localizer.Format("wsSpec.locked", waitsFor);
            card.IsReadOnly = !IsAnswerable || card.IsLocked;
            card.Sync(draft?.Answers.GetValueOrDefault(card.Slug), _sent?.Answers.GetValueOrDefault(card.Slug));
        }

        CountText = _localizer.Format("inbox.decide.count", cards.Count(c => !c.IsLocked));
        AnsweredCount = cards.Count(c => c.IsAnswered && !c.IsLocked);
        SentText = _sent is null ? null : _localizer.Format("inbox.sent", SentTime(_sent.At));
        Refresh();
    }

    // The draft lives in the hub (draft-store): the card reads its answer back from there.
    private void SetAnswer(string slug, CardAnswer answer) =>
        _hub.Apply(new DraftAnswerSet(WorkspaceId!, slug, answer, _time.GetUtcNow()) { Repository = Home?.Repository });

    // after-send: the button waits for a changed pick once the answers are sent.
    private bool CanSend() =>
        IsAnswerable && !_isSending && !IsConfirming && AnsweredCount > 0 && !IsSent(Answered());

    // send-beside-terminal: beside another agent the developer confirms first, as in the chat composer.
    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        if ((Home ?? RepositoryHome.Of(_hub)).OtherAgentActiveIn(WorkspaceId!) is not OtherAgent.None and var other)
        {
            ConfirmText = OtherAgentTexts.Question(_localizer, other);
            IsConfirming = true;
            return;
        }

        await DeliverAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ConfirmSendAsync()
    {
        IsConfirming = false;
        await DeliverAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private void CancelConfirm() => IsConfirming = false;

    [RelayCommand]
    private void OpenFolder()
    {
        if (_path is not null)
        {
            _folders.Open(_path);
        }
    }

    // message-text, resend-scope: the header, then one line per answered card in card order; the picks stay.
    private async Task DeliverAsync()
    {
        var home = Home ?? RepositoryHome.Of(_hub);
        var answers = Answered();
        var text = string.Join("\n", [_localizer.Format("inbox.copy.header", WorkspaceId!), .. AnswerLines()]);

        SendErrorText = null;
        _isSending = true;
        Refresh();
        bool isSent;
        try
        {
            isSent = _conversations is not null && await _conversations.SendAsync(home.Repository, WorkspaceId!, text).ConfigureAwait(true);
        }
        finally
        {
            _isSending = false;
            Refresh();
        }

        // send-feedback: the page stays; 看對話 is one click away.
        if (isSent)
        {
            _hub.Apply(new DraftSent(WorkspaceId!, answers, _time.GetUtcNow()) { Repository = home.Repository });
            ShowSent(_notifications, _localizer, _localizer.Get("inbox.sent.toast"), home, () => ShowChat(ChatFocus.End));
            return;
        }

        // send-error-place: the line stays in the group until the next send; the Snackbar says it too.
        SendErrorText = _localizer.Format("inbox.send.error", FailureReason(home, WorkspaceId!, _localizer));
        _notifications?.Show(SendErrorText);
    }

    /// <summary>
    /// Says that a message reached the agent, with 看對話 (send-feedback); without it when the developer is in another
    /// repository by now, which does not have that conversation.
    /// </summary>
    internal static void ShowSent(INotificationService? notifications, Localizer localizer, string text, RepositoryHome home, Action showChat)
    {
        if (!home.IsCurrent)
        {
            notifications?.Show(text);
            return;
        }

        notifications?.Show(text, localizer.Get("inbox.sent.openChat"), () =>
        {
            if (home.IsCurrent)
            {
                showChat();
            }
        });
    }

    /// <summary>
    /// Why a send did not reach the agent: the last line of the stderr tail of an app session the send left failed;
    /// otherwise the agent just did not get it. The 規格 tab's review says it the same way.
    /// </summary>
    internal static string FailureReason(RepositoryHome home, string workspaceId, Localizer localizer) =>
        home.State is { } state
        && WorkspaceSessions.Find(state, workspaceId) is { State: AgentSessionState.Failed, StdErrTail: { } tail }
        && tail.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) is { } line
            ? line
            : localizer.Get("inbox.send.noAnswer");

    /// <summary>One line per answered card in card order, as a send writes them (message-text).</summary>
    internal IReadOnlyList<string> AnswerLines() =>
    [
        .. Cards.Where(c => c.IsAnswered && !c.IsLocked).Select(c => c.Question.Length > 0
            ? _localizer.Format("inbox.send.line", c.Slug, c.Question, c.AnswerText)
            : _localizer.Format("inbox.send.lineNoQuestion", c.Slug, c.AnswerText)),
    ];

    /// <summary>The answers that count, by slug: what a send sends.</summary>
    internal Dictionary<string, CardAnswer> Answered() =>
        Cards.Where(c => c.IsAnswered && !c.IsLocked && c.Answer is not null).ToDictionary(c => c.Slug, c => c.Answer!, StringComparer.Ordinal);

    /// <summary>The answers that count and differ from the ones last sent: what 送出 review would send anew.</summary>
    internal int UnsentCount =>
        Answered().Count(a => _sent is null || !_sent.Answers.TryGetValue(a.Key, out var was) || was != a.Value);

    private bool IsSent(Dictionary<string, CardAnswer> answers) =>
        _sent is { } sent
        && sent.Answers.Count == answers.Count
        && answers.All(a => sent.Answers.TryGetValue(a.Key, out var was) && was == a.Value);

    private void Refresh()
    {
        SendLabel = _isSending ? _localizer.Get("inbox.sending") : _localizer.Format("inbox.send", AnsweredCount);
        SendCommand.NotifyCanExecuteChanged();
    }

    // HH:mm on the developer's today, M/d HH:mm on another day.
    private string SentTime(DateTimeOffset at)
    {
        var zone = _time.LocalTimeZone;
        var local = TimeZoneInfo.ConvertTime(at, zone);
        var today = TimeZoneInfo.ConvertTime(_time.GetUtcNow(), zone).Date;
        return local.ToString(local.Date == today ? "HH:mm" : "M/d HH:mm", CultureInfo.InvariantCulture);
    }
}

/// <summary>One Open entry of a workspace: the question, its options (建議 on the recommended one), 其他, and 理由.</summary>
public sealed partial class DecisionCardViewModel : ObservableObject
{
    private readonly OpenView _entry;
    private readonly Action<string, CardAnswer> _answer;
    private readonly string _pickedLabel;
    private readonly string _waitingText;
    private readonly string _sentLabel;

    // True while the card shows the hub's draft: those changes are not new picks.
    private bool _syncing;

    public DecisionCardViewModel(string workspaceId, OpenView entry, Localizer localizer, Action<string, CardAnswer> answer)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(localizer);
        _entry = entry;
        _answer = answer;
        _pickedLabel = localizer.Get("inbox.card.picked");
        _waitingText = localizer.Get("inbox.card.waiting");
        _sentLabel = localizer.Get("inbox.card.sent");
        WorkspaceId = workspaceId;
        Slug = entry.Name;
        Question = entry.Question ?? string.Empty;
        var recommend = entry.Recommend?.Trim();
        var recommendText = localizer.Get("inbox.card.recommend");
        Options =
        [
            .. OptionTexts(entry).Select((text, index) => new CardOptionViewModel(
                index, text, string.Equals(text, recommend, StringComparison.Ordinal), recommendText,
                $"InboxCardOption-{workspaceId}-{entry.Name}-{index}", Pick)),
        ];
        OtherLabel = localizer.Get("inbox.card.other");
        OtherPlaceholder = localizer.Get("inbox.card.otherPlaceholder");
        WhyText = string.IsNullOrWhiteSpace(entry.Why) ? null : localizer.Format("inbox.card.why", entry.Why);
        HintText = Question.Length == 0 && Options.Count == 0 ? localizer.Get("inbox.card.unformatted") : null;
        _stateText = _waitingText;
    }

    public string WorkspaceId { get; }

    public string Slug { get; }

    /// <summary>"{workspace id}-{slug}": the suffix of the card's AutomationIds.</summary>
    public string Key => $"{WorkspaceId}-{Slug}";

    /// <summary>The radio group of the card's options and 其他.</summary>
    public string GroupName => $"InboxCard|{WorkspaceId}|{Slug}";

    public string Question { get; }

    /// <summary>What a screen reader reads for the card: the question, or the slug of an entry without one.</summary>
    public string AccessibleName => Question.Length > 0 ? Question : Slug;

    public IReadOnlyList<CardOptionViewModel> Options { get; }

    /// <summary>其他.</summary>
    public string OtherLabel { get; }

    public string OtherPlaceholder { get; }

    /// <summary>"理由：…", or null when the entry has no why.</summary>
    public string? WhyText { get; }

    /// <summary>
    /// The hint of an entry that came without question and options (unformatted-open-entry); null otherwise.
    /// </summary>
    public string? HintText { get; }

    /// <summary>True when the card only shows the entry: no pick, no 其他 (read-only-card).</summary>
    [ObservableProperty]
    private bool _isReadOnly;

    /// <summary>True while the entry's after: names an entry still in Open; a locked card cannot be answered.</summary>
    [ObservableProperty]
    private bool _isLocked;

    /// <summary>"等「&lt;after&gt;」回答後才能決定" while <see cref="IsLocked"/>; null otherwise.</summary>
    [ObservableProperty]
    private string? _lockedText;

    /// <summary>"已選，待送出" once an answer that counts is picked; null otherwise.</summary>
    [ObservableProperty]
    private string? _pickedText;

    /// <summary>The chip on the card: "等你決定", "已選，待送出", or "已送出" while its answer is the one last sent.</summary>
    [ObservableProperty]
    private string _stateText;

    /// <summary>True when the card has an option, or 其他 with text.</summary>
    [ObservableProperty]
    private bool _isAnswered;

    /// <summary>True while the card's answer is the one last sent (the chip reads 已送出).</summary>
    [ObservableProperty]
    private bool _isSent;

    /// <summary>
    /// For an entry with <c>comment: c&lt;n&gt;</c> (line-question, inbox-source): "來自留言 c&lt;n&gt; · &lt;line&gt;" on the 規格
    /// tab (OpenCardSource-&lt;slug&gt;), "來自規格留言 c&lt;n&gt; · &lt;line&gt;" in the inbox; null for any other entry.
    /// </summary>
    [ObservableProperty]
    private string? _sourceText;

    /// <summary>The source link's AutomationId: OpenCardSource-&lt;slug&gt; on the 規格 tab, InboxCardSource-&lt;key&gt; in the inbox.</summary>
    [ObservableProperty]
    private string? _sourceAutomationId;

    private Action? _openSource;

    /// <summary>The source link: the thread of the comment on the 規格 tab (opened from the inbox).</summary>
    [RelayCommand]
    private void OpenSource() => _openSource?.Invoke();

    /// <summary>The line comment the entry came from (<c>comment: c&lt;n&gt;</c>, line-question); null for any other entry.</summary>
    internal string? CommentId => _entry.Fields?.GetValueOrDefault("comment")?.Trim() is { Length: > 0 } comment ? comment : null;

    /// <summary>Sets the source line and what its link opens; null text for an entry without a comment.</summary>
    internal void SetSource(string? text, string? automationId, Action? open)
    {
        SourceText = text;
        SourceAutomationId = automationId;
        _openSource = open;
    }

    /// <summary>Picking 其他 shows its text box; picking it sets the card's draft answer.</summary>
    [ObservableProperty]
    private bool _isOtherSelected;

    [ObservableProperty]
    private string _otherText = string.Empty;

    /// <summary>The hub's draft answer of this card; null when nothing is picked.</summary>
    internal CardAnswer? Answer { get; private set; }

    /// <summary>The picked option's text, or the 其他 text.</summary>
    internal string AnswerText => Options.FirstOrDefault(o => o.IsSelected)?.Text ?? OtherText.Trim();

    /// <summary>Whether this card shows the entry as it is now (an edited question or option makes a new card).</summary>
    internal bool Shows(OpenView entry) =>
        string.Equals(entry.Name, _entry.Name, StringComparison.Ordinal)
        && string.Equals(entry.Question, _entry.Question, StringComparison.Ordinal)
        && string.Equals(entry.Recommend, _entry.Recommend, StringComparison.Ordinal)
        && string.Equals(entry.Why, _entry.Why, StringComparison.Ordinal)
        && OptionTexts(entry).SequenceEqual(OptionTexts(_entry), StringComparer.Ordinal);

    /// <summary>Shows the hub's draft answer of this card (null: nothing picked) and whether it is the one last sent.</summary>
    internal void Sync(CardAnswer? answer, CardAnswer? sent)
    {
        _syncing = true;
        try
        {
            Answer = answer;
            foreach (var option in Options)
            {
                option.IsSelected = answer?.Option == option.Index;
            }

            IsOtherSelected = answer is { Option: null };
            if (answer is { Option: null })
            {
                OtherText = answer.Other ?? string.Empty;
            }

            IsAnswered = answer is not null && (answer.Option is not null || !string.IsNullOrWhiteSpace(answer.Other));
            PickedText = IsAnswered ? _pickedLabel : null;
            IsSent = IsAnswered && answer == sent;
            StateText = IsSent ? _sentLabel : PickedText ?? _waitingText;
        }
        finally
        {
            _syncing = false;
        }
    }

    partial void OnIsOtherSelectedChanged(bool value)
    {
        if (value && !_syncing && CanAnswer)
        {
            _answer(Slug, new CardAnswer(null, OtherText));
        }
    }

    partial void OnOtherTextChanged(string value)
    {
        if (IsOtherSelected && !_syncing && CanAnswer)
        {
            _answer(Slug, new CardAnswer(null, value));
        }
    }

    private void Pick(int index)
    {
        if (!_syncing && CanAnswer)
        {
            _answer(Slug, new CardAnswer(index, null));
        }
    }

    private bool CanAnswer => !IsReadOnly && !IsLocked;

    // open-card-rule: the options split at "|", in order.
    private static IEnumerable<string> OptionTexts(OpenView entry) =>
        entry.Options.SelectMany(o => o.Split('|')).Select(o => o.Trim()).Where(o => o.Length > 0);
}

/// <summary>One option of a decision card; checking it sets the card's draft answer.</summary>
public sealed partial class CardOptionViewModel(int index, string text, bool isRecommended, string recommendText, string automationId, Action<int> picked)
    : ObservableObject
{
    public int Index { get; } = index;

    public string Text { get; } = text;

    public bool IsRecommended { get; } = isRecommended;

    /// <summary>建議.</summary>
    public string RecommendText { get; } = recommendText;

    /// <summary>InboxCardOption-{workspace id}-{slug}-{index}.</summary>
    public string AutomationId { get; } = automationId;

    [ObservableProperty]
    private bool _isSelected;

    // A radio button that loses its check is not an answer: only a check picks.
    partial void OnIsSelectedChanged(bool value)
    {
        if (value)
        {
            picked(Index);
        }
    }
}

/// <summary>A workspace with manual cases not passed at HEAD; no button until the detail page's 驗收 tab exists.</summary>
public sealed class VerifyItemViewModel : InboxItemViewModel
{
    /// <inheritdoc />
    public override string Heading => KindText;

    public VerifyItemViewModel(string workspaceId, IReadOnlyList<string> caseIds, Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(caseIds);
        ArgumentNullException.ThrowIfNull(localizer);
        WorkspaceId = workspaceId;
        CaseIds = caseIds;
        KindText = localizer.Get("inbox.section.verify");
        Text = localizer.Format("inbox.verify.text", caseIds.Count, string.Join(localizer.Get("inbox.verify.separator"), caseIds));
    }

    /// <summary>要你驗收.</summary>
    public string KindText { get; }

    /// <summary>"還有 N 個 case 要你手動檢查：&lt;ids&gt;".</summary>
    public string Text { get; }

    public IReadOnlyList<string> CaseIds { get; }
}

/// <summary>A merged workspace: 收尾 asks once, then runs <c>sforge close</c>; a failure stays on the item.</summary>
public sealed partial class CloseItemViewModel : InboxItemViewModel
{
    /// <inheritdoc />
    public override string Heading => TitleText;

    private readonly IWorkspaceCloser _closer;
    private readonly INotificationService _notifications;
    private readonly Localizer _localizer;
    private readonly string _title;

    public CloseItemViewModel(WorkspaceInfo workspace, string? baseBranch, IWorkspaceCloser closer, INotificationService notifications, Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(localizer);
        _closer = closer;
        _notifications = notifications;
        _localizer = localizer;
        _title = workspace.Title;
        WorkspaceId = workspace.Id;
        TitleText = localizer.Get("inbox.close.title");
        MergedText = localizer.Get("workspaces.badge.merged");
        KindText = localizer.Get("inbox.section.close");
        Text = localizer.Format("inbox.close.text", string.IsNullOrWhiteSpace(baseBranch) ? localizer.Get("inbox.close.baseUnknown") : baseBranch);
        CloseLabel = localizer.Get("inbox.close.button");
        ConfirmText = localizer.Get("inbox.close.confirmText");
        CancelLabel = localizer.Get("inbox.close.cancel");
        ConfirmLabel = localizer.Get("inbox.close.confirm");
    }

    /// <summary>已合併 可以收尾 (the item's name; the page shows it as the 已合併 chip and 可以收尾).</summary>
    public string TitleText { get; }

    /// <summary>已合併.</summary>
    public string MergedText { get; }

    /// <summary>可以收尾.</summary>
    public string KindText { get; }

    /// <summary>"分支已合併進 &lt;base&gt;。收尾會執行 sforge close。"</summary>
    public string Text { get; }

    public string CloseLabel { get; }

    public string ConfirmText { get; }

    public string CancelLabel { get; }

    public string ConfirmLabel { get; }

    /// <summary>True while the confirmation shows.</summary>
    [ObservableProperty]
    private bool _isConfirming;

    /// <summary>"無法收尾：…" after a failed close; null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    [RelayCommand]
    private void Close()
    {
        ErrorText = null;
        IsConfirming = true;
    }

    [RelayCommand]
    private void Cancel() => IsConfirming = false;

    // The closer refreshes the list after a close, which takes the item away.
    [RelayCommand]
    private async Task ConfirmAsync()
    {
        IsConfirming = false;
        var error = await _closer.CloseAsync(Home?.Repository, WorkspaceId!).ConfigureAwait(true);
        if (error is null)
        {
            _notifications.Show(_localizer.Format("inbox.close.done", _title));
        }
        else
        {
            ErrorText = _localizer.Format("inbox.close.error", error);
        }
    }
}
