using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The permission mode button on the 對話 page: a running chat switches, a new chat only saves the default (mode-switch).</summary>
public sealed class ChatPageModeTests : IDisposable
{
    private const string Draft = "ChatRow-draft";

    private static readonly Guid C1 = Guid.Parse("c1000000-0000-0000-0000-000000000001");

    private readonly ChatHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeWebBridge _web = new();
    private ChatsViewModel? _chats;

    public ChatPageModeTests() => _theme.Start();

    public void Dispose()
    {
        _theme.Dispose();
        _h.Dispose();
    }

    private static string Key(Guid chat) => "ChatRow-" + chat.ToString("D");

    private HeaderView Header => _web.Posted.Select(m => m switch
    {
        ConversationMessage c => c.Header,
        HeaderMessage h => h.Header,
        _ => null,
    }).Last(h => h is not null)!;

    // The entries the page shows now: the last full message and the entry messages after it.
    private List<EntryView> Entries
    {
        get
        {
            var at = _web.Posted.FindLastIndex(m => m is ConversationMessage);
            var entries = ((ConversationMessage)_web.Posted[at]).Entries.ToList();
            foreach (var entry in _web.Posted.Skip(at + 1).OfType<EntryMessage>().Select(m => m.Entry))
            {
                var known = entries.FindIndex(e => e.Id == entry.Id);
                if (known < 0)
                {
                    entries.Add(entry);
                }
                else
                {
                    entries[known] = entry;
                }
            }

            return entries;
        }
    }

    private MessageBoxViewModel Box => _chats!.Page!.Box;

    private PermissionModeView Mode()
    {
        var mode = Box.Mode;
        Assert.NotNull(mode);
        return mode;
    }

    private ChatsViewModel Create()
    {
        var chats = new ChatsViewModel(
            _h.Hub, _h.Conversations, _h.Sessions, new FakeClaudeTranscripts(), new Localizer(AppLocale.TraditionalChinese), _h.Time, _theme, _h.Links,
            new FakeWorkspaceOpener(), new FakeNavigationService());
        Assert.IsType<ChatPageViewModel>(chats.Page).Attach(_web);
        _web.Receive(new ReadyMessage());
        _web.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
        return chats;
    }

    // A chat whose claude runs in auto, idle after its first turn; the default auto.
    private void RunningChat()
    {
        _h.Hub.Apply(new AgentSessionOpened(C1, null, "chat-c100", Now) { IsChat = true, WorkingDirectory = Repo });
        _h.Hub.Apply(new MessageSent(C1, "look at X", Now));
        _h.Hub.Apply(new ChatEventReceived(new AssistantText(C1, "ok"), Now));
        _h.Hub.Apply(new ChatEventReceived(new TurnCompleted(C1, "success", false, "ok", 0.1m, 0.1m), Now));
        _h.Conversations.Modes[C1] = PermissionMode.Auto;
    }

    // As in ChatPanelModeTests: what follows claude's answer to a switch runs when the test gives that answer.
    private static void Inline(Action action)
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            action();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    [Fact]
    [Trait("AC", "chat-mode.pick")]
    public void RunningChat_PickSavesTheDefault_AndSwitchesItsClaude()
    {
        RunningChat();
        var chats = _chats = Create();
        chats.Selected = Assert.Single(chats.Rows, r => r.Key == Key(C1));
        Assert.Equal((PermissionMode.Auto, "自動"), (Mode().Mode, Mode().Text));

        Inline(() => Box.PickModeCommand.Execute(PermissionMode.AcceptEdits));

        Assert.Equal([PermissionMode.AcceptEdits], _h.Conversations.SavedDefaults);
        Assert.Equal([(C1, PermissionMode.AcceptEdits)], _h.Conversations.ModeSets);
        Assert.Equal((true, "切換到自動接受修改…"), (Mode().IsSwitching, Mode().Text));

        _h.Conversations.CompleteModeSet();
        _h.Hub.Apply(new ChatEventReceived(new PermissionModeChanged(C1, PermissionMode.AcceptEdits), Now));

        Assert.Equal((PermissionMode.AcceptEdits, "自動接受修改", false), (Mode().Mode, Mode().Text, Mode().IsSwitching));
        Assert.Single(Entries, e => e.Text == "權限模式改為「自動接受修改」");
    }

    [Fact]
    [Trait("AC", "chat-mode.pick-idle")]
    public void NewChat_ShowsTheDefault_AndAPickOnlySavesIt()
    {
        _chats = Create();
        Assert.Equal((Draft, PermissionMode.Auto, "自動"), (Header.Conversation, Mode().Mode, Mode().Text));
        var posted = _web.Posted.Count;

        Inline(() => Box.PickModeCommand.Execute(PermissionMode.Manual));

        Assert.Equal([PermissionMode.Manual], _h.Conversations.SavedDefaults);
        Assert.Equal((PermissionMode.Manual, "手動確認", false), (Mode().Mode, Mode().Text, Mode().IsSwitching));
        Assert.Empty(_h.Conversations.ModeSets);
        Assert.Empty(_web.Posted.Skip(posted).OfType<EntryMessage>());
    }
}
