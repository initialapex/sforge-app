using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What happens on the detail page while the agent has stopped: time goes on, the hub changes, a send fails.</summary>
public sealed class PausedAgentTests
{
    private const string Text = "First.\nSecond.\nThird.\nFourth.\nWhich one do you want?";
    private static readonly Guid S = StopHarness.S1;

    private readonly StopHarness _s = new();

    private ForgeHub Hub => _s.Hub;

    private WorkspaceDetailViewModel Open(params OpenView[] open)
    {
        _s.TaipeiClock();
        _s.Workspace(Req(open: open));
        return _s.Page();
    }

    // The page runs what its timer brings on the context it was made in; without one that is at once.
    private (WorkspaceDetailViewModel Page, StageBeside Stage) OpenWithoutContext()
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var page = Open();
            return (page, _s.H.Stage(page));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    private void StartTurn(string text = "go") => Hub.Apply(new MessageSent(S, text, _s.Time.GetUtcNow()));

    private void Chat(ChatEvent e) => Hub.Apply(new ChatEventReceived(e, _s.Time.GetUtcNow()));

    private void EndTurn(string text = Text, bool isError = false)
    {
        Chat(new AssistantText(S, text));
        Chat(new TurnCompleted(S, "success", isError, text, 0.1m, 0.1m));
    }

    private async Task Send(WorkspaceDetailViewModel page, params string[] slugs)
    {
        foreach (var slug in slugs)
        {
            Card(page, slug).Options[1].IsSelected = true;
        }

        page.Review.SubmitCommand.Execute(null);
        await page.Review.ConfirmSubmitCommand.ExecuteAsync(null);
        StartTurn("answers");
    }

    private static DecisionCardViewModel Card(WorkspaceDetailViewModel page, string slug) => page.OpenGroup!.Cards.Single(c => c.Slug == slug);

    [Fact]
    [Trait("AC", "stage.says-what-waits")]
    public void AtTheReset_TheOpenPageSaysThatWorkCanGoOn_ByItself()
    {
        var (_, stage) = OpenWithoutContext();
        StartTurn();
        Chat(new UsageLimitReached(S, "five_hour", Now.AddHours(2)));
        EndTurn("You\'ve hit your limit", isError: true);

        _s.Time.Advance(TimeSpan.FromHours(2) - TimeSpan.FromSeconds(1));
        Assert.Equal(("用量上限", "14:00 重置", null), stage.Says);
        Assert.Equal("已達 5 小時用量上限，14:00 重置", _s.H.Row().LastText);

        _s.Time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(("需要你", "用量上限已重置，可以繼續", "繼續"), stage.Says);
        Assert.Equal("5 小時用量上限已在 14:00 重置，可以繼續", _s.H.Row().LastText);
    }

    // A timer takes no more than some weeks.
    [Fact]
    [Trait("AC", "stage.far-reset")]
    public void AResetFarAway_StillTurnsOver()
    {
        var (page, stage) = OpenWithoutContext();
        StartTurn();
        Chat(new UsageLimitReached(S, "monthly", Now.AddDays(70)));
        EndTurn("You\'ve hit your limit", isError: true);
        Assert.Equal(BannerState.Paused, page.Banner!.State);
        Assert.StartsWith("已達用量上限，", _s.H.Row().LastText, StringComparison.Ordinal);
        Assert.Equal(("用量上限", null), (stage.Says.State, stage.Says.Go));

        _s.Time.Advance(TimeSpan.FromDays(69));
        Assert.Equal(("用量上限", null), (stage.Says.State, stage.Says.Go));

        _s.Time.Advance(TimeSpan.FromDays(2));

        Assert.Equal(("需要你", "用量上限已重置，可以繼續", "繼續"), stage.Says);
        Assert.EndsWith("可以繼續", _s.H.Row().LastText, StringComparison.Ordinal);
    }

    [Fact]
    public void AReplyBeingTyped_AndTheOpenText_StayOverHubChanges()
    {
        var page = Open();
        StartTurn();
        EndTurn();
        page.Paused!.ReplyText = "The fir";
        page.Paused.ToggleCommand.Execute(null);

        _s.Reread(Req(goal: "Another goal"));

        Assert.Equal(("The fir", true, Text), (page.Paused!.ReplyText, page.Paused.IsExpanded, page.Paused.ShownText));
    }

    [Fact]
    public void AReplyBeingTyped_StaysOverATurnThatStartedElsewhere_ButNotOverAnotherWorkspace()
    {
        var page = Open();
        StartTurn();
        EndTurn();
        page.Paused!.ReplyText = "The fir";

        StartTurn();
        Assert.Null(page.Paused);
        EndTurn("Something else?");
        Assert.Equal(("The fir", "Something else?"), (page.Paused!.ReplyText, page.Paused.Text));

        page.Open("w2");
        page.Open("w1");
        Assert.Equal(string.Empty, page.Paused!.ReplyText);
    }

    // The start of claude fails: the hub says so before the send returns.
    [Fact]
    public async Task AReplyThatMadeTheAgentFail_StaysInSight_AndCanBeSentAgain()
    {
        var page = Open();
        StartTurn();
        EndTurn();
        page.Paused!.ReplyText = "The first one";
        _s.Conversations.SendGate = new TaskCompletionSource<bool>();

        var sending = page.Paused.SendCommand.ExecuteAsync(null);
        Hub.Apply(new AgentSessionEnded(S, false, -1, "no claude", _s.Time.GetUtcNow()));
        _s.Conversations.SendGate.SetResult(false);
        await sending;

        Assert.Equal(BannerState.Failed, page.Banner!.State);
        Assert.Equal(("The first one", "無法送出：no claude"), (page.Paused?.ReplyText, page.Paused?.ErrorText));

        _s.Conversations.SendGate = null;
        await page.Paused!.SendCommand.ExecuteAsync(null);
        StartTurn();
        Assert.Null(page.Paused);
    }

    [Fact]
    public async Task BesideAnotherAgent_AReplyAsksFirst()
    {
        var page = Open();
        StartTurn();
        EndTurn();
        Hub.Apply(new AgentSessionEnded(S, true, 0, null, _s.Time.GetUtcNow()));
        var paused = page.Paused!;
        paused.ReplyText = "Go on";
        _s.H.List(Ws("w1", "spec", AgentActivity.Running, _s.Time.GetUtcNow().AddMinutes(1)));

        await paused.SendCommand.ExecuteAsync(null);
        Assert.Empty(_s.Conversations.Sent);
        Assert.Equal(("終端機裡已有 agent 在這個工作區工作，仍要再啟動一個？", "仍要送出"), (paused.ErrorText, paused.SendLabel));

        await paused.SendCommand.ExecuteAsync(null);
        Assert.Equal([("w1", "Go on")], _s.Conversations.Sent);
        Assert.Null(paused.ErrorText);
    }

    [Fact]
    public async Task AResendThatFails_SaysWhy_AndTheNextOneThatWorksClearsIt()
    {
        var page = Open(DetailHarness.Open("a"), DetailHarness.Open("b"));
        await Send(page, "a", "b");
        EndTurn();
        Assert.Equal(["a：y", "b：y"], page.Banner!.NotTakenLines);

        _s.Conversations.Result = false;
        await page.ResendAnswersCommand.ExecuteAsync(null);
        Assert.Equal("無法送出：agent 沒有收到訊息", page.ResendError);

        _s.Conversations.Result = true;
        await page.ResendAnswersCommand.ExecuteAsync(null);
        StartTurn("again");
        Assert.Null(page.ResendError);
        Assert.Null(page.Banner!.NotTakenText);
    }

    [Fact]
    public async Task AnOptionThatTheAgentChanged_IsNotSentAgainAsTheAnswer()
    {
        var page = Open(DetailHarness.Open("a"), DetailHarness.Open("b"));
        await Send(page, "a", "b");
        EndTurn();

        _s.Reread(Req(open: [DetailHarness.Open("a", options: ["y", "z"]), DetailHarness.Open("b")]));

        Assert.Equal(["b：y"], page.Banner!.NotTakenLines);
        Assert.False(Card(page, "a").IsNotTaken);
        await page.ResendAnswersCommand.ExecuteAsync(null);
        Assert.DoesNotContain("- a（", _s.Conversations.Sent[^1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACardFollowsItsAnswer_SentTakenLater_NotTaken_Changed()
    {
        var page = Open(DetailHarness.Open("a"), DetailHarness.Open("b"));
        await Send(page, "a");
        Assert.Equal(("已送出，等 agent 收下", true), (Card(page, "a").StateText, Card(page, "a").IsSent));

        EndTurn();
        Assert.Equal(("agent 還沒收下你的答案：y（可以改選）", false, true), (Card(page, "a").StateText, Card(page, "a").IsSent, Card(page, "a").IsNotTaken));
        Assert.Equal("等你決定", Card(page, "b").StateText);

        Card(page, "a").Options[0].IsSelected = true;
        Assert.Equal(("已選，待送出", false), (Card(page, "a").StateText, Card(page, "a").IsNotTaken));

        // 再送一次 still names and sends what was sent (resend-scope decision).
        Assert.Equal(["a：y"], page.Banner!.NotTakenLines);
    }

    [Fact]
    [Trait("AC", "stage.says-what-waits")]
    public void AQuestionSeenAppearing_SaysHowLongItWaits_AndOneSeenFirstDoesNot()
    {
        Hub.Apply(new WaitStartsKept(_s.Time.GetUtcNow()));
        var page = Open();
        _s.Time.Advance(TimeSpan.FromMinutes(1));
        _s.Reread(Req(open: [DetailHarness.Open("a")]));
        _s.Time.Advance(TimeSpan.FromMinutes(3));
        _s.Reread(Req(open: [DetailHarness.Open("a")]));
        Assert.Equal("已等 3 分鐘", _s.H.Row().TimeText);

        var other = new StopHarness();
        other.Hub.Apply(new WaitStartsKept(other.Time.GetUtcNow()));
        other.Workspace(Req(open: [DetailHarness.Open("a")]));
        other.Page();
        Assert.Null(other.H.Row().TimeText);
    }
}
