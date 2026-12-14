using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The panel of a workspace whose agent has not started (start-message, terminal-also-running).</summary>
public sealed class ChatPanelStartTests : IDisposable
{
    private readonly ChatHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "chat.start")]
    public void NotStarted_OffersForge_AndAStartButton()
    {
        _h.Panel.Show(A);

        Assert.Equal("量測匯出", _h.Header.Title);
        Assert.Equal("lead 還沒啟動。", _h.Header.Notice);
        Assert.Equal("未啟動", _h.Header.StateText);
        Assert.Equal("none", _h.Header.StateKey);
        Assert.Equal("/sforge:forge", _h.Header.Composer!.Prefill);
        Assert.Equal("啟動", _h.Header.Composer.ButtonText);
        Assert.True(_h.Header.Composer.IsEnabled);
        Assert.Null(_h.Header.Composer.Warning);
        Assert.False(_h.Header.CanStop);
        Assert.Empty(_h.Entries);
    }

    [Fact]
    [Trait("AC", "chat.start")]
    public void Start_SendsTheComposersText_AndTellsThePageItWent()
    {
        _h.Panel.Show(A);

        _h.Page.Receive(new SendMessage(A, "/sforge:forge"));

        Assert.Equal([(A, "/sforge:forge")], _h.Conversations.Sent);
        Assert.True(Assert.Single(_h.Page.Posted.OfType<SendResultMessage>()).Sent);
    }

    [Theory]
    [InlineData(AgentActivity.Running)]
    [InlineData(AgentActivity.Waiting)]
    [Trait("AC", "chat.start")]
    public void TerminalAgentInTheWorkspace_Warns_AndAsksOnceMore(AgentActivity activity)
    {
        _h.List(Ws(A, "量測匯出", activity));
        _h.Panel.Show(A);
        Assert.Equal("終端機裡已有 agent 在這個工作區工作，再啟動一個會兩個同時改檔案。", _h.Header.Composer!.Warning);

        _h.Page.Receive(new SendMessage(A, "go"));

        Assert.Empty(_h.Conversations.Sent);
        Assert.Single(_h.Page.Posted.OfType<ConfirmStartMessage>());

        _h.Page.Receive(new SendMessage(A, "go", Confirmed: true));

        Assert.Equal([(A, "go")], _h.Conversations.Sent);
    }

    [Fact]
    [Trait("AC", "chat.start")]
    public void ClaudeCannotStart_ShowsWhy_AndTheTextStays()
    {
        _h.Panel.Show(A);
        _h.Conversations.Result = false;

        _h.Page.Receive(new SendMessage(A, "go"));
        _h.Open(SA, A);
        _h.Hub.Apply(new AgentSessionEnded(SA, false, -1, "claude was not found", Now));

        Assert.False(Assert.Single(_h.Page.Posted.OfType<SendResultMessage>()).Sent);
        Assert.Equal("failed", _h.Header.StateKey);
        Assert.Equal("失敗", _h.Header.StateText);
        var line = Assert.Single(_h.Entries);
        Assert.Equal(EntryKind.Failure, line.Kind);
        Assert.Equal("無法啟動 agent：claude was not found", line.Text);
        Assert.True(_h.Header.Composer!.IsEnabled);
    }
}
