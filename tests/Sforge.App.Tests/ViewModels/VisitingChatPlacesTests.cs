using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The row, the panel and the warnings of workspace B while the app's chat of workspace A works in it (visiting-agent-link).</summary>
public sealed class VisitingChatPlacesTests : IDisposable
{
    private readonly ChatHarness _h = new();

    public VisitingChatPlacesTests()
    {
        _h.Hub.Apply(new AgentSessionOpened(SA, A, "chat-1", Now) { IsChat = true, WorkingDirectory = Repo });
        _h.Say(SA, "go");
        _h.List(
            Ws(A, "量測匯出") with { Sessions = new ListedSessions([]) },
            Ws(B, "設定視窗", AgentActivity.Running) with { Sessions = new ListedSessions([new(SA.ToString(), AgentActivity.Running, Now.AddMinutes(1))]) });
    }

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "agent-state.visiting-chat")]
    public void TheRow_IsRunning_WithoutTheTerminalMark()
    {
        var list = new WorkspacesViewModel(_h.Hub, new FakeWorkspaceSource(), new Localizer(AppLocale.TraditionalChinese), _h.Time);

        var row = list.Groups.SelectMany(g => g.Rows).Single(r => r.Id == B);

        Assert.Equal(("執行中", false), (row.StateText, row.ShowTerminal));
    }

    [Fact]
    [Trait("AC", "agent-state.visiting-chat")]
    public void Chat_ShowsTheVisitingChat_UntilTheWorkspaceHasItsOwn()
    {
        _h.Panel.Show(B);
        Assert.Equal((A, "量測匯出"), (_h.Panel.WorkspaceId, _h.Header.Title));

        _h.Open(SB, B);
        _h.Panel.Show(B);

        Assert.Equal((B, "設定視窗"), (_h.Panel.WorkspaceId, _h.Header.Title));
    }

    [Fact]
    [Trait("AC", "agent-state.visiting-chat")]
    public void StartingAnotherAgentHere_Warns_AndNamesTheAppsChat()
    {
        _h.Panel.ShowToStart(B);
        AssertNamesTheChat(_h.Header.Composer!.Warning);

        _h.Page.Receive(new SendMessage(B, "go"));

        Assert.Empty(_h.Conversations.Sent);
        AssertNamesTheChat(Assert.Single(_h.Page.Posted.OfType<ConfirmStartMessage>()).Question);

        _h.Page.Receive(new SendMessage(B, "go", Confirmed: true));

        Assert.Equal([(B, "go")], _h.Conversations.Sent);
    }

    private static void AssertNamesTheChat(string? text)
    {
        Assert.NotNull(text);
        Assert.Contains("對話", text, StringComparison.Ordinal);
        Assert.DoesNotContain("終端機", text, StringComparison.Ordinal);
    }
}
