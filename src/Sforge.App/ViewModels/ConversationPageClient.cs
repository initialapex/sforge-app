using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Theming;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The app side of one chat web page (src/Sforge.App.Web/chat) that shows one conversation of the hub. The page sends
/// <c>ready</c>, this answers <c>init</c>, the page answers <c>init-ack</c>; from then on the page gets the whole
/// conversation when the shown one changes, and one message per changed entry or head. What is shown, its head, and
/// what the page asks of it belong to the subclass: the chat panel or the 對話 page.
/// </summary>
public abstract partial class ConversationPageClient : ObservableObject, IWebPageClient
{
    /// <summary>Growing text reaches the page at most this often.</summary>
    private static readonly TimeSpan TextInterval = TimeSpan.FromMilliseconds(50);

    private readonly ThemeService _theme;
    private readonly IAgentSessions? _sessions;
    private readonly ILinkOpener? _links;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly ITimer? _textTimer;
    private IWebBridge? _page;

    // What the page shows.
    private Transcript? _transcript;
    private HeaderView? _header;

    // Asked for before the page was connected.
    private ChatFocus _waitingFocus;

    // Growing text that came within the interval after the last one; a following entry sends it at once.
    private AgentMessage? _heldText;
    private bool _textJustSent;

    protected ConversationPageClient(ThemeService theme, Localizer localizer, ForgeHub? hub, IAgentSessions? sessions, ILinkOpener? links, TimeProvider? time)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _theme = theme;
        Localizer = localizer;
        Hub = hub;
        _sessions = sessions;
        _links = links;
        _status = localizer.Get("chatPanel.connecting");
        if (hub is not null && time is not null)
        {
            _textTimer = time.CreateTimer(_ => OnContext(SendHeldText), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            hub.Changed += (_, e) => OnHubChanged(e);
        }
    }

    /// <summary>The page this client talks to.</summary>
    public virtual Uri Source => WebPages.Chat;

    [ObservableProperty]
    private string _status;

    /// <summary>True while the page is there and answers; the view shows <see cref="Status"/> otherwise.</summary>
    [ObservableProperty]
    private bool _isConnected;

    protected Localizer Localizer { get; }

    protected ForgeHub? Hub { get; }

    public void Attach(IWebBridge bridge)
    {
        ArgumentNullException.ThrowIfNull(bridge);
        if (_page is not null)
        {
            _page.MessageReceived -= OnPageMessage;
        }

        IsConnected = false;
        _page = bridge;
        _page.MessageReceived += OnPageMessage;
    }

    public void OnLoadFailed(string reason)
    {
        IsConnected = false;
        Status = Localizer.Format("chatPanel.failed", reason);
    }

    /// <summary>The transcript of the shown conversation; null when there is none.</summary>
    protected abstract Transcript? TranscriptOf(HubState state);

    /// <summary>The head of the shown conversation.</summary>
    protected abstract HeaderView Header(HubState state);

    /// <summary>A message of the page that is about the shown conversation: a send, 停止, and the like.</summary>
    protected abstract void Receive(BridgeMessage message);

    /// <summary>Sends what the page shows from the start: the head and every entry of the shown conversation.</summary>
    protected void SendConversation()
    {
        _heldText = null;
        if (Hub is null)
        {
            return;
        }

        _transcript = TranscriptOf(Hub.State);
        _header = Header(Hub.State);
        Post(new ConversationMessage(_header, [.. (_transcript?.Entries ?? []).Select(e => ConversationText.Entry(e, Localizer))]));
    }

    /// <summary>Scrolls the page to and focuses <paramref name="focus"/>, once it is connected.</summary>
    protected void RequestFocus(ChatFocus focus)
    {
        _waitingFocus = focus;
        SendFocus();
    }

    /// <summary>Sends the head again when it changed.</summary>
    protected void SendHeader(HubState state)
    {
        var header = Header(state);
        if (header != _header)
        {
            _header = header;
            Post(new HeaderMessage(header));
        }
    }

    // The page hears nothing before its handshake: it gets the whole conversation after it.
    protected void Post(BridgeMessage message)
    {
        if (IsConnected)
        {
            _page?.Post(message);
        }
    }

    /// <summary>The shown conversation's changes: a new transcript is sent whole, otherwise each changed entry.</summary>
    protected virtual void OnHubChanged(HubChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var state = e.State;
        var transcript = TranscriptOf(state);
        if (transcript?.SessionId != _transcript?.SessionId)
        {
            SendConversation();
            return;
        }

        var before = _transcript;
        _transcript = transcript;
        foreach (var entry in ChangedEntries(before, transcript, e))
        {
            SendEntry(entry);
        }

        SendHeader(state);
    }

    private void OnPageMessage(object? sender, BridgeMessage message)
    {
        switch (message)
        {
            case ReadyMessage when _page is not null:
                IsConnected = false;
                _page.Post(new InitMessage(_theme.Current, Localizer.Locale.ToTag(), Localizer.Table()));
                _theme.Attach(_page);
                break;
            case InitAckMessage ack:
                Status = Localizer.Format("chatPanel.connected", ack.StringCount, ack.Locale, ack.Theme.ToWire());
                IsConnected = true;
                SendConversation();
                SendFocus();
                break;
            case AnswerMessage answer:
                _sessions?.AnswerPermission(
                    answer.RequestId,
                    answer.Allow ? PermissionAnswer.AllowOnce
                        : PermissionAnswer.Deny(string.IsNullOrWhiteSpace(answer.Reason) ? null : answer.Reason.Trim()));
                break;
            case OpenLinkMessage link:
                _links?.Open(link.Url);
                break;
            default:
                Receive(message);
                break;
        }
    }

    private void SendFocus()
    {
        if (IsConnected && _waitingFocus != ChatFocus.None)
        {
            SendHeldText();
            Post(new FocusMessage(_waitingFocus));
            _waitingFocus = ChatFocus.None;
        }
    }

    // The conversation's own inputs name the entries they touched; a prompt's and a session's end name the inbox's
    // changes only, so those entries are found by comparing.
    private static IEnumerable<TranscriptEntry> ChangedEntries(Transcript? before, Transcript? after, HubChangedEventArgs e)
    {
        if (after is null || ReferenceEquals(before, after))
        {
            return [];
        }

        return e.IsConversationOnly
            ? e.Changes.OfType<TranscriptEntryChanged>().Select(c => c.Entry)
            : after.Entries.Where((entry, at) => before is null || at >= before.Entries.Count || !ReferenceEquals(entry, before.Entries[at]));
    }

    private void SendEntry(TranscriptEntry entry)
    {
        if (entry is AgentMessage { IsComplete: false } text)
        {
            if (_textJustSent)
            {
                _heldText = text;
                return;
            }

            SendText(text);
            return;
        }

        if (_heldText?.Id == entry.Id)
        {
            _heldText = null;
        }

        if (_heldText is { } held)
        {
            SendText(held);
        }

        Post(new EntryMessage(ConversationText.Entry(entry, Localizer)));
    }

    private void SendText(AgentMessage text)
    {
        _heldText = null;
        _textJustSent = true;
        _textTimer?.Change(TextInterval, Timeout.InfiniteTimeSpan);
        Post(new EntryMessage(ConversationText.Entry(text, Localizer)));
    }

    private void SendHeldText()
    {
        _textJustSent = false;
        if (_heldText is { } held)
        {
            SendText(held);
        }
    }

    // The timer fires on its own thread; the client and the page belong to the thread that created the client.
    private void OnContext(Action action)
    {
        if (_context is null || SynchronizationContext.Current == _context)
        {
            action();
        }
        else
        {
            _context.Post(_ => action(), null);
        }
    }
}
