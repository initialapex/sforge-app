using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.PermissionCardHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A tool that guard did not check, on 概要 and in the chat panel (unchecked-tools, unchecked-session-allow).</summary>
public sealed class PermissionUncheckedCardTests
{
    private static readonly SessionRule Rule = new("Edit", null);

    private static PermissionAsked Edit(Guid session) =>
        Request("p", "Edit", new { file_path = "a.txt", old_string = "a", new_string = "b" }, PermissionRisk.Unchecked) with { SessionId = session, SessionRule = Rule };

    [Fact]
    [Trait("AC", "permission-card.unchecked")]
    public void AnUncheckedTool_SaysSo_HasNoDefault_AndKeepsTheSessionButton()
    {
        var h = new PermissionCardHarness();
        h.Ask(Edit(S));

        var card = Assert.IsType<PermissionItemViewModel>(Assert.Single(h.Page().AgentCards));

        Assert.Equal((true, "sforge guard 沒有檢查這個工具。請看過內容再決定。"), (card.View.IsUnchecked, card.View.NoticeText));
        Assert.Equal((false, false, false), (card.IsAllowDefault, card.IsDenyDefault, card.IsWarning));
        Assert.Equal("這段 session 都允許 Edit", card.AllowSessionLabel);

        card.AllowForSessionCommand.Execute(null);
        Assert.Equal([("p", PermissionAnswer.AllowForSession(Rule))], h.H.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "permission-card.unchecked")]
    public void TheChatPanel_AllowsAnUncheckedToolForTheSession()
    {
        using var h = new ChatHarness();
        h.Open(ChatHarness.SA, ChatHarness.A);
        h.Panel.Show(ChatHarness.A);
        h.Hub.Apply(new PermissionRequested(Edit(ChatHarness.SA), ChatHarness.Now));
        Assert.True(h.Entries[^1].Permission!.IsUnchecked);

        h.Page.Receive(new AnswerMessage("p", true, null, true));

        Assert.Equal([("p", PermissionAnswer.AllowForSession(Rule))], h.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "permission-card.unchecked")]
    public void ACommandThatGuardAllows_IsNotMarked_AndAllowsOnceByDefault()
    {
        var h = new PermissionCardHarness();
        h.Ask(Request("p", "Bash", new { command = "git status" }, PermissionRisk.Normal));

        var card = Assert.IsType<PermissionItemViewModel>(Assert.Single(h.Page().AgentCards));

        Assert.Equal((false, null, true), (card.View.IsUnchecked, card.View.NoticeText, card.IsAllowDefault));
    }
}

/// <summary>The card of an answer that came too late, on 概要 and in the chat panel (refused-permission).</summary>
public sealed class PermissionRefusedTests
{
    private const string Refused = "這個請求已經取消，你的回答沒有送出。";

    [Fact]
    [Trait("AC", "permission-card.refused")]
    public void TheCardStays_SaysTheAnswerWasNotSent_AndNothingWaits()
    {
        var h = new PermissionCardHarness();
        h.Ask(Request("p", "Bash", new { command = "git push" }, PermissionRisk.Normal));
        var page = h.Page();

        h.H.Hub.Apply(new PermissionResolved("p", DetailHarness.Now) { Refused = true });

        var card = Assert.IsType<PermissionItemViewModel>(Assert.Single(page.AgentCards));
        Assert.Equal(("請求已取消", Refused, "git push"), (card.View.KindText, card.View.SendErrorText, card.View.CommandText));
        Assert.NotEqual(BannerState.Waiting, page.Banner!.State);

        card.CloseCommand.Execute(null);
        Assert.Empty(page.AgentCards);
    }

    [Fact]
    [Trait("AC", "permission-card.refused")]
    public void InTheChatPanel_TheCardStaysUntilItIsClosed()
    {
        using var h = new ChatHarness();
        h.Open(ChatHarness.SA, ChatHarness.A);
        h.Panel.Show(ChatHarness.A);
        h.Hub.Apply(new PermissionRequested(InboxHub.Ask(ChatHarness.SA, "p", "git push", PermissionRisk.Normal), ChatHarness.Now));

        h.Hub.Apply(new PermissionResolved("p", ChatHarness.Now) { Refused = true });
        Assert.Equal((EntryKind.Permission, Refused), (h.Entries[^1].Kind, h.Entries[^1].Permission?.SendErrorText));

        h.Page.Receive(new DismissPermissionMessage("p"));
        Assert.Equal((EntryKind.Line, null as PermissionView), (h.Entries[^1].Kind, h.Entries[^1].Permission));
        Assert.Empty(h.Hub.State.Refused);
    }
}
