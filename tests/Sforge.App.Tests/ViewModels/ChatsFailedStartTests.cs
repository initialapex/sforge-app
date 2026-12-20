using Sforge.App.Core.Bridge;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A new chat whose agent does not start, over the app's real conversations: the page shows it and why.</summary>
public sealed class ChatsFailedStartTests : IDisposable
{
    private const string Reason = "no sforge.exe";

    private readonly ChatHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeWebBridge _web = new();

    public ChatsFailedStartTests() => _theme.Start();

    public void Dispose()
    {
        _theme.Dispose();
        _h.Dispose();
    }

    private ChatsViewModel Create()
    {
        // Without a sforge.exe no claude is ever created.
        var sessions = new AgentSessions(_h.Hub, _ => throw new NotSupportedException(), new NoPermissions(), _h.Time, sforge: new NoSforge());
        var chats = new ChatsViewModel(
            _h.Hub, sessions, sessions, new FakeClaudeTranscripts(), new Localizer(AppLocale.TraditionalChinese), _h.Time, _theme, _h.Links,
            new FakeWorkspaceOpener(), new FakeNavigationService());
        Assert.IsType<ChatPageViewModel>(chats.Page).Attach(_web);
        _web.Receive(new ReadyMessage());
        _web.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
        return chats;
    }

    [Fact]
    [Trait("AC", "guard.refuse-without")]
    public async Task ItsRowTakesTheDraftsPlace_AndTheConversationShowsTheMessageAndTheReason()
    {
        // An earlier chat with the same message failed too: the new one is the one to show.
        var earlier = Guid.NewGuid();
        _h.Hub.Apply(new AgentSessionOpened(earlier, null, "chat-earlier", Now.AddMinutes(-5)) { IsChat = true, WorkingDirectory = Repo });
        _h.Hub.Apply(new MessageSent(earlier, "look at X", Now.AddMinutes(-5)));
        _h.Hub.Apply(new AgentSessionEnded(earlier, false, -1, Reason, Now.AddMinutes(-5)));
        var chats = Create();
        chats.NewChatCommand.Execute(null);
        _web.Receive(new DraftMessage("look at X", "ChatRow-draft"));

        _web.Receive(new SendMessage(null, "look at X", false, "ChatRow-draft"));
        await Task.Yield();

        var failed = Assert.Single(_h.Hub.State.Sessions, s => s.SessionId != earlier);
        Assert.Equal(failed.SessionId, chats.Selected?.SessionId);
        Assert.True(chats.Selected!.IsFailed);
        Assert.DoesNotContain(chats.Rows, r => r.IsDraft);
        var shown = _web.Posted.OfType<ConversationMessage>().Last();
        Assert.Contains(shown.Entries, e => e.Text == "look at X");
        Assert.Contains(shown.Entries, e => e.Text.Contains(Reason, StringComparison.Ordinal));
        Assert.Contains(new SendResultMessage(null, true, "ChatRow-draft"), _web.Posted);
    }

    private sealed class NoSforge : ISforgeFinder
    {
        public Task<string> FindAsync(string known, string folder, CancellationToken cancellationToken = default) =>
            Task.FromException<string>(new SforgeNotFoundException(Reason));
    }

    private sealed class NoPermissions : IPermissionEvents
    {
        public event EventHandler<PermissionAsked>? PermissionAsked { add { } remove { } }

        public event EventHandler<PermissionWithdrawn>? PermissionWithdrawn { add { } remove { } }

        public bool Answer(string requestId, PermissionAnswer answer) => false;
    }
}
