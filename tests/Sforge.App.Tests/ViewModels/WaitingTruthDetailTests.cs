using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The banner, the badge and the number of the workspace detail: what waits, what was sent, and an agent that only stopped.</summary>
public sealed class WaitingTruthDetailTests
{
    private const string Text = "First.\nSecond.\nThird.\nFourth.\nWhich one do you want?";
    private static readonly Guid S = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");

    private readonly DetailHarness _h = new();
    private readonly FakeConversations _conversations = new();

    private WorkspaceDetailViewModel Open(params OpenView[] open)
    {
        _h.Time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("test+8", TimeSpan.FromHours(8), "test+8", "test+8"));
        _h.List(Ws("w1", "spec"));
        Read(open);
        _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        return Page();
    }

    private WorkspaceDetailViewModel Page()
    {
        var page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.TraditionalChinese), _h.Time, new FakeChatPanel(), null, _conversations, _h.Notifications);
        page.Open("w1");
        return page;
    }

    private void Read(params OpenView[] open) => _h.Read("w1", Req(open: open), Verify());

    private void StartTurn() => _h.Hub.Apply(new MessageSent(S, "go", _h.Time.GetUtcNow()));

    private void Chat(ChatEvent e) => _h.Hub.Apply(new ChatEventReceived(e, _h.Time.GetUtcNow()));

    private void EndTurn(string text = Text, bool isError = false)
    {
        Chat(new AssistantText(S, text));
        Chat(new TurnCompleted(S, "success", isError, text, 0.1m, 0.1m));
    }

    private async Task Send(WorkspaceDetailViewModel page, params string[] slugs)
    {
        foreach (var slug in slugs)
        {
            page.OpenGroup!.Cards.Single(c => c.Slug == slug).Options[1].IsSelected = true;
        }

        page.Review.SubmitCommand.Execute(null);
        await page.Review.ConfirmSubmitCommand.ExecuteAsync(null);
        StartTurn();
    }

    // The badge, and whether the banner names that many questions.
    private void Counts(WorkspaceDetailViewModel page, int count)
    {
        Assert.Equal(count == 0 ? null : $"{count} 待決定", page.SpecBadge);
        if (count == 0)
        {
            Assert.NotEqual(BannerState.Waiting, page.Banner!.State);
        }
        else
        {
            Assert.Equal(BannerState.Waiting, page.Banner!.State);
            Assert.Equal($"有 {count} 項等你決定", _h.Stage(page).Text);
        }
    }

    [Fact]
    [Trait("AC", "waiting-truth.text-question")]
    [Trait("AC", "stage.says-what-waits")]
    public async Task AnAgentThatStoppedWithText_ShowsIt_AndTakesAReply()
    {
        var page = Open();
        StartTurn();
        EndTurn();

        Assert.Equal((BannerState.Paused, "lead 停下來了", true), (page.Banner!.State, _h.Stage(page).Says.State, page.Banner.CanDismiss));
        var paused = Assert.IsType<PausedAgentViewModel>(page.Paused);
        Assert.Equal((Text, "Third.\nFourth.\nWhich one do you want?", false), (paused.Text, paused.TailText, paused.IsExpanded));
        Assert.False(paused.SendCommand.CanExecute(null));

        // A reply that the agent did not get stays in the box.
        paused.ReplyText = "The first one";
        _conversations.Result = false;
        await paused.SendCommand.ExecuteAsync(null);
        Assert.Equal(("The first one", "無法送出：agent 沒有收到訊息"), (paused.ReplyText, paused.ErrorText));

        _conversations.Result = true;
        await paused.SendCommand.ExecuteAsync(null);
        Assert.Equal(("w1", "The first one"), _conversations.Sent[^1]);
        StartTurn();
        Assert.Equal((BannerState.Running, null), (page.Banner!.State, page.Paused));
    }

    [Fact]
    [Trait("AC", "waiting-truth.dismiss")]
    public void NothingToDo_MakesTheStoppedAgentIdle_UntilItsNextTurnEnds()
    {
        var page = Open();
        StartTurn();
        EndTurn();

        page.DismissFailureCommand.Execute(null);
        Assert.Equal((BannerState.Idle, null), (page.Banner!.State, page.Paused));

        StartTurn();
        EndTurn("Done?");
        Assert.Equal((BannerState.Paused, "Done?"), (page.Banner!.State, page.Paused?.Text));
    }

    [Theory]
    [InlineData("five_hour", 2, "已達 5 小時用量上限，14:00 重置")]
    [InlineData("seven_day", 45, "已達每週用量上限，12/13（週日）09:00 重置")]
    [InlineData("seven_day", null, "已達每週用量上限")]
    [Trait("AC", "waiting-truth.usage-limit")]
    [Trait("AC", "stage.says-what-waits")]
    public void AUsageLimit_SaysWhichAndUntilWhen_WithoutClaudesText(string limit, int? hours, string text)
    {
        var page = Open();
        StartTurn();
        Chat(new UsageLimitReached(S, limit, hours is { } h ? Now.AddHours(h) : null));
        EndTurn("You've hit your limit", isError: true);

        Assert.Equal((BannerState.Paused, text), (page.Banner!.State, _h.Row().LastText));
        Assert.Equal("用量上限", _h.Stage(page).Says.State);
        Assert.Null(page.Paused?.Text);
    }

    [Fact]
    [Trait("AC", "waiting-truth.usage-limit")]
    [Trait("AC", "stage.says-what-waits")]
    public void AfterTheReset_TheBannerSaysThatWorkCanGoOn_AndNothingWaits()
    {
        Open();
        StartTurn();
        Chat(new UsageLimitReached(S, "five_hour", Now.AddHours(2)));
        EndTurn("You've hit your limit", isError: true);
        _h.Time.Advance(TimeSpan.FromHours(3));

        var page = Page();

        Assert.Equal((BannerState.Paused, "5 小時用量上限已在 14:00 重置，可以繼續"), (page.Banner!.State, _h.Row().LastText));
        Assert.Equal("用量上限已重置，可以繼續", _h.Stage(page).Text);
        Assert.DoesNotContain(WorkRows.Of(_h.Hub.State), r => r.IsWaiting);
    }

    [Fact]
    [Trait("AC", "waiting-truth.sent")]
    public async Task SentAnswers_AreNotCountedInTheirTurn_AndOnesNotTaken_CountAndCanBeSentAgain()
    {
        var page = Open(DetailHarness.Open("a"), DetailHarness.Open("b"));
        Counts(page, 2);

        await Send(page, "a", "b");
        Counts(page, 0);
        Assert.Null(page.Banner!.NotTakenText);

        EndTurn();
        Counts(page, 2);
        Assert.Equal("agent 還沒收下你的答案", page.Banner!.NotTakenText);

        Read(DetailHarness.Open("b"));
        Counts(page, 1);
        await page.ResendAnswersCommand.ExecuteAsync(null);
        StartTurn();
        Assert.Equal(2, _conversations.Sent.Count);
        var again = _conversations.Sent[^1].Text;
        Assert.Contains("- b（Q?）：y", again, StringComparison.Ordinal);
        Assert.DoesNotContain("- a（", again, StringComparison.Ordinal);
        Counts(page, 0);

        Read();
        EndTurn();
        Assert.Null(page.Banner!.NotTakenText);
        Counts(page, 0);
    }

    [Fact]
    [Trait("AC", "waiting-truth.partial-sent")]
    public async Task AQuestionThatWasNotSent_IsTheOneThatCounts()
    {
        var page = Open(DetailHarness.Open("a"), DetailHarness.Open("b"));

        await Send(page, "a");

        Counts(page, 1);
        Assert.Equal("另 1 個答案已送出", page.Banner!.SentCountText);
    }

    [Fact]
    [Trait("AC", "waiting-truth.one-count")]
    public void TheBanner_TheBadge_TheNumber_AndTheRow_CountTheQuestionsThatCanBeAnswered()
    {
        var page = Open(DetailHarness.Open("a"), DetailHarness.Open("b"), DetailHarness.Open("c", after: "b"));
        Counts(page, 2);
        Assert.Equal(2, RowCards());

        Read(DetailHarness.Open("a"), DetailHarness.Open("c", after: "b"));
        Counts(page, 2);
        Assert.Equal(2, RowCards());

        int RowCards() => WorkspaceAttention.Of(_h.Hub.State, _h.Hub.State.Workspaces[0], _h.Hub.State.Details["w1"]).UnlockedOpen;
    }
}
