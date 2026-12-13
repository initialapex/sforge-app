using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Messages and stopping from the panel (queued-message, stop-behavior).</summary>
public sealed class ChatPanelSendTests : IDisposable
{
    private readonly ChatHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "chat.send")]
    public void WhileTheAgentWorks_TheComposerStaysOpen_AndSaysWhenTheMessageArrives()
    {
        _h.Open(SA, A);
        _h.Panel.Show(A);
        Assert.Equal("給 lead 的訊息", _h.Header.Composer!.Placeholder);
        Assert.Equal("送出", _h.Header.Composer.ButtonText);
        Assert.Null(_h.Header.Composer.Prefill);

        _h.Say(SA, "one");

        Assert.Equal("執行中", _h.Header.StateText);
        Assert.True(_h.Header.Composer!.IsEnabled);
        Assert.Equal("agent 正在工作，訊息會在它這一步做完後送到", _h.Header.Composer.Placeholder);
        Assert.Equal((EntryKind.Me, "one"), (Assert.Single(_h.Entries).Kind, _h.Entries[0].Text));

        _h.Page.Receive(new SendMessage(A, "two"));
        Assert.Equal([(A, "two")], _h.Conversations.Sent);
    }

    [Fact]
    [Trait("AC", "chat.send")]
    public void EndedSession_TakesTheNextMessage_WithoutATerminalQuestion()
    {
        _h.Open(SA, A);
        _h.Say(SA, "one");
        _h.Hub.Apply(new AgentSessionEnded(SA, false, 1, "boom", Now));
        _h.List(Ws(A, "量測匯出", AgentActivity.Waiting));
        _h.Panel.Show(A);

        _h.Page.Receive(new SendMessage(A, "two"));

        // The app has a session here: the list's state is its own, not a terminal's.
        Assert.Equal([(A, "two")], _h.Conversations.Sent);
        Assert.Empty(_h.Page.Posted.OfType<ConfirmStartMessage>());
    }

    [Fact]
    [Trait("AC", "chat.stop")]
    public void Stop_ShowsWhileATurnRunsOrWaits_AndStopsIt()
    {
        _h.Open(SA, A);
        _h.Panel.Show(A);
        Assert.False(_h.Header.CanStop);

        _h.Say(SA, "one");
        Assert.True(_h.Header.CanStop);
        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(SA, "p", "git push", PermissionRisk.Normal), Now));
        Assert.True(_h.Header.CanStop);
        Assert.Equal("等你", _h.Header.StateText);

        _h.Page.Receive(new StopTurnMessage(A));
        Assert.Equal([A], _h.Conversations.Stopped);

        _h.Hub.Apply(new PermissionResolved("p", Now));
        _h.EndTurn(SA, interrupted: true);

        Assert.False(_h.Header.CanStop);
        Assert.Equal("閒置", _h.Header.StateText);
        Assert.Equal("你停止了這一輪", _h.Entries[^1].Text);
        Assert.Equal("這個請求已取消", _h.Entries[^2].Text);
        Assert.All(_h.Entries.Skip(1), e => Assert.Equal(EntryKind.Line, e.Kind));
    }
}
