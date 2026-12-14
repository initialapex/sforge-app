using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The 對話 page: the app's sessions of the repository (chat-page).</summary>
public sealed class ChatViewModelTests : IDisposable
{
    private const string C = "20261212-c";
    private static readonly Guid SC = Guid.Parse("cccccccc-3333-3333-3333-333333333333");

    private readonly ChatHarness _h = new();
    private readonly FakeChatPanel _chat = new();

    public void Dispose() => _h.Dispose();

    private ChatViewModel Create() => new(_h.Hub, _chat, new Localizer(AppLocale.TraditionalChinese), _h.Time);

    private void OpenAt(Guid session, string workspace, int minutesAgo) =>
        _h.Hub.Apply(new AgentSessionOpened(session, workspace, workspace + "-lead", Now.AddMinutes(-minutesAgo)));

    private void SayAt(Guid session, int minutesAgo) => _h.Hub.Apply(new MessageSent(session, "x", Now.AddMinutes(-minutesAgo)));

    // A idle since 1 h; B waits for a permission since 29 min; C works since 2 min.
    private void ThreeSessions()
    {
        _h.List(Ws(A, "量測匯出"), Ws(B, "設定視窗"), Ws(C, "第三個"));
        OpenAt(SA, A, 60);
        OpenAt(SB, B, 60);
        SayAt(SB, 30);
        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(SB, "p", "x", PermissionRisk.Normal), Now.AddMinutes(-29)));
        OpenAt(SC, C, 60);
        SayAt(SC, 2);
    }

    [Fact]
    [Trait("AC", "sessions-page.list")]
    public void WaitingFirst_ThenTheLatestActivity()
    {
        ThreeSessions();

        var page = Create();

        Assert.Equal(
            [
                new SessionRowViewModel(B, "設定視窗", "lead", "waiting", "等你", "29 分鐘前"),
                new SessionRowViewModel(C, "第三個", "lead", "working", "執行中", "2 分鐘前"),
                new SessionRowViewModel(A, "量測匯出", "lead", "idle", "閒置", "1 小時前"),
            ],
            page.Rows);
        Assert.False(page.IsEmpty);
    }

    [Fact]
    [Trait("AC", "sessions-page.list")]
    public void ClickingARow_ShowsItInThePanel()
    {
        ThreeSessions();
        var page = Create();

        page.OpenCommand.Execute(page.Rows[1]);

        Assert.Equal([(C, ChatFocus.None)], _chat.Shown);
    }

    [Fact]
    [Trait("AC", "sessions-page.list")]
    public void NoSession_SaysWhereToStartOne_AndANewOneAppears()
    {
        var page = Create();
        Assert.True(page.IsEmpty);
        Assert.Equal("app 還沒有啟動過 agent。從工作區列的「對話」啟動。", page.EmptyText);

        _h.Open(SA, A);

        Assert.False(page.IsEmpty);
        Assert.Equal(A, Assert.Single(page.Rows).WorkspaceId);
    }

    [Fact]
    [Trait("AC", "sessions-page.list")]
    public void SessionOfAWorkspaceThatLeftTheList_IsNotShown()
    {
        ThreeSessions();
        var page = Create();

        _h.List(Ws(A, "量測匯出"));

        Assert.Equal([A], page.Rows.Select(r => r.WorkspaceId));
    }
}
