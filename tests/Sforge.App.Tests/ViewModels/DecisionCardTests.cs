using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.Fakes.InboxHub;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// What the cards of a waiting question and of an Open entry hold: enough to decide, one answer for every screen, and what
/// was filled in when the question is cancelled.
/// </summary>
public sealed class DecisionCardTests : IDisposable
{
    private const string FiveLines = "重新連線的事件只帶一個裝置 id。\n目前整份清單會重新載入。\n40 台裝置要 2.1 秒。\n只換一列要 0.05 秒。\n所以要先決定更新的範圍。";

    private readonly DecisionBench _b = new();

    public void Dispose() => _b.Dispose();

    private void AssertNothingPicked(QuestionItemViewModel card) =>
        Assert.All(card.Cards, c => Assert.All(c.Options, o => Assert.False(o.IsSelected)));

    // ---------- decision-card.missing-fields ----------

    [Fact]
    [Trait("AC", "decision-card.missing-fields")]
    public void AnOldQuestion_IsStillAnswered()
    {
        _b.Ask("q", Scope);
        Assert.Null(_b.Card.Cards[0].Content.Cause);

        _b.Card.Cards[0].Options[0].IsSelected = true;
        _b.Pass(5.1);

        Assert.Equal(new Dictionary<string, string> { ["要更新哪些列？"] = "只更新一列" }, Assert.Single(_b.Agents.Answers).Answer.Answers);
    }

    // ---------- decision-card.unknown-format ----------

    [Fact]
    [Trait("AC", "decision-card.unknown-format")]
    public void AQuestionWithAnUnreadableDescription_IsStillAnswered()
    {
        _b.Ask("q", new AskedQuestion("範圍", "哪一種？", new("CSV", "優點：快。補充說明。缺點：醜。"), new("Excel", "優點：好看。缺點：慢。")));
        Assert.True(_b.Card.Cards[0].Content.IsUnread);

        _b.Card.Cards[0].Options[0].IsSelected = true;
        _b.Pass(5.1);

        Assert.Equal(new Dictionary<string, string> { ["哪一種？"] = "CSV" }, Assert.Single(_b.Agents.Answers).Answer.Answers);
    }

    // ---------- decision-card.original-text-back ----------

    [Fact]
    [Trait("AC", "decision-card.original-text-back")]
    public void TheAgentGetsItsOwnQuestionAndLabel()
    {
        const string Question = "格式還沒定。\n要匯出成哪一種格式？";
        _b.Ask("q", new AskedQuestion("格式", Question, new("CSV (Recommended)", "優點：快。缺點：沒有格式。"), new("Excel", "優點：好看。缺點：慢。")));
        var card = _b.Card.Cards[0];
        Assert.Equal(("要匯出成哪一種格式？", "CSV"), (card.Content.Question, card.Content.Options[0].Label));

        card.Options[0].IsSelected = true;
        _b.Pass(5.1);

        Assert.Equal(new Dictionary<string, string> { [Question] = "CSV (Recommended)" }, Assert.Single(_b.Agents.Answers).Answer.Answers);
    }

    // ---------- decision-card.background ----------

    [Fact]
    [Trait("AC", "decision-card.background")]
    public void WithoutACause_TheLeadsLastText_IsTheBackground()
    {
        _b.Chat(new AssistantText(S, "先看一下程式碼的結構，再決定要怎麼做這件事情。"));
        _b.Chat(new AssistantText(S, FiveLines));
        _b.Chat(new ToolCalled(S, "agent-1", "Agent", System.Text.Json.JsonSerializer.SerializeToElement(new { description = "look", prompt = "p" })));
        _b.Chat(new AssistantText(S, "subagent 自己寫的一段很長的文字，不是 lead 寫的，所以不能當背景。") { ParentToolUseId = "agent-1" });

        _b.Ask("q", Scope);

        Assert.Equal(FiveLines, _b.Card.Cards[0].BackgroundText);
        Assert.Equal(FiveLines, _b.PanelEntry("q").Ask!.Questions[0].Content!.Background);
    }

    [Fact]
    [Trait("AC", "decision-card.background")]
    public void WithACause_ThereIsNoBackground()
    {
        _b.Chat(new AssistantText(S, FiveLines));

        _b.Ask("q", Scope with { Question = "整份更新太慢。\n要更新哪些列？" });

        Assert.Equal(("整份更新太慢。", null), (_b.Card.Cards[0].Content.Cause, _b.Card.Cards[0].BackgroundText));
    }

    [Theory]
    [Trait("AC", "decision-card.background")]
    [InlineData("我來問你一下。", false)]
    [InlineData(FiveLines, true)]
    public void AShortText_OrOneOfTheTurnBefore_IsNoBackground(string text, bool turnEnds)
    {
        _b.Chat(new AssistantText(S, text));
        if (turnEnds)
        {
            _b.Chat(new TurnCompleted(S, "success", false, "ok", 0.1m, 0.1m));
            _b.Say("繼續");
        }

        _b.Ask("q", Scope);

        Assert.Equal((null, null), (_b.Card.Cards[0].Content.Cause, _b.Card.Cards[0].BackgroundText));
    }

    // ---------- decision-card.recommend-match ----------

    [Fact]
    [Trait("AC", "decision-card.recommend-match")]
    public void ARecommendedOption_IsNeverPickedForTheDeveloper()
    {
        _b.Ask("q", new AskedQuestion("格式", "哪一種？", new("CSV", "優點：快。缺點：醜。建議：比較快。"), new("Excel", "優點：好看。缺點：慢。")));
        _b.H.Read("w1", Req(Open("a", "Q?", ["CSV", "Excel"])), null);

        Assert.Equal(0, _b.Card.Cards[0].Content.Recommended);
        AssertNothingPicked(_b.Card);
        var open = Assert.Single(_b.Page.OpenGroup!.Cards);
        Assert.Equal(0, open.Content.Recommended);
        Assert.All(open.Options, o => Assert.False(o.IsSelected));
        _b.Pass(30);
        Assert.Empty(_b.Agents.Answers);
    }

    // ---------- decision-card.shared-picks ----------

    [Fact]
    [Trait("AC", "decision-card.shared-picks")]
    public void APickOnThePage_ShowsInThePanel_AndTheOtherWayRound()
    {
        _b.Ask("q", Limit, Notice);

        _b.Card.Cards[0].Options[1].IsSelected = true;
        Assert.Equal([1], _b.PanelEntry("q").Ask!.Questions[0].Draft!.Options);

        _b.Web.Receive(new AskPickMessage("q", 1, [], "寄信"));
        Assert.Equal((true, "寄信"), (_b.Card.Cards[1].IsOtherSelected, _b.Card.Cards[1].OtherText));
        Assert.True(_b.Card.Cards[0].Options[1].IsSelected);
        Assert.True(_b.Card.SendCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "decision-card.shared-picks")]
    public void LeavingThePage_KeepsThePicksAndTheText()
    {
        _b.Ask("q", Limit, Notice);
        _b.Card.Cards[0].Options[0].IsSelected = true;
        _b.Card.Cards[1].IsOtherSelected = true;
        _b.Card.Cards[1].OtherText = "寄信";

        _b.Page.Open("w2");
        _b.Page.Open("w1");
        var other = _b.NewPage();
        other.Open("w1");

        foreach (var card in new[] { _b.Card, Assert.IsType<QuestionItemViewModel>(Assert.Single(other.AgentCards)) })
        {
            Assert.True(card.Cards[0].Options[0].IsSelected);
            Assert.Equal((true, "寄信"), (card.Cards[1].IsOtherSelected, card.Cards[1].OtherText));
        }

        Assert.Equal([new QuestionPick([0]), new QuestionPick([], "寄信")], _b.Hub.State.QuestionDrafts["q"].Picks);
    }

    [Fact]
    [Trait("AC", "decision-card.shared-picks")]
    public void OneSend_AnswersEverywhere()
    {
        _b.Ask("q", Limit, Notice);
        _b.Card.Cards[0].Options[1].IsSelected = true;
        _b.Web.Receive(new AskPickMessage("q", 1, [0]));

        _b.Card.SendCommand.Execute(null);
        _b.Web.Receive(new AskSendNowMessage("q"));

        Assert.Equal(
            new Dictionary<string, string> { ["等多久算逾時？"] = "30 秒", ["怎麼通知？"] = "訊息列" }, Assert.Single(_b.Agents.Answers).Answer.Answers);
        Assert.Empty(_b.Page.AgentCards);
        Assert.NotNull(_b.Page.Receipt);
        Assert.Equal(EntryKind.Answered, _b.PanelEntry("q").Kind);
        Assert.Empty(_b.Hub.State.QuestionDrafts);
    }

    [Fact]
    [Trait("AC", "decision-card.shared-picks")]
    public void APickInThePanel_CountsDownOnBothSides_AndEitherTakesItBack()
    {
        _b.Ask("q", Scope);

        _b.Web.Receive(new AskPickMessage("q", 0, [1]));

        Assert.Equal("將送出：更新整份清單", _b.Countdown.Text);
        Assert.Equal("將送出：更新整份清單", _b.PanelEntry("q").Ask!.Countdown!.Text);
        _b.Web.Receive(new AskUndoMessage("q"));
        Assert.Null(_b.Card.Countdown);
        Assert.Null(_b.PanelEntry("q").Ask!.Countdown);
        _b.Pass(30);
        Assert.Empty(_b.Agents.Answers);
    }

    // ---------- decision-card.multi-index ----------

    [Fact]
    [Trait("AC", "decision-card.multi-index")]
    public void ThreeQuestions_SayWhatIsAnswered_AndNameWhatIsNot()
    {
        _b.Ask("q", Scope, Limit, Notice);

        _b.Card.Cards[0].Options[0].IsSelected = true;

        Assert.Equal([("更新方式", "只更新一列"), ("逾時", null), ("通知方式", null)], _b.Card.Cards.Select(c => (c.Header, c.AnswerText)));
        Assert.Equal("還有 2 題沒回答：逾時、通知方式", _b.Card.MissingText);
        Assert.False(_b.Card.SendCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "decision-card.multi-index")]
    public void ThreeAnswers_CanBeSent_AndNothingCountsDown()
    {
        _b.Ask("q", Scope, Limit, Notice);

        foreach (var card in _b.Card.Cards)
        {
            card.Options[1].IsSelected = true;
        }

        Assert.Equal(["更新整份清單", "30 秒", "對話框"], _b.Card.Cards.Select(c => c.AnswerText));
        Assert.Null(_b.Card.MissingText);
        Assert.True(_b.Card.SendCommand.CanExecute(null));
        Assert.Null(_b.Card.Countdown);
        _b.Pass(30);
        Assert.Empty(_b.Agents.Answers);
    }

    // ---------- decision-card.cancelled ----------

    private CancelledQuestionsViewModel Cancelled()
    {
        _b.Ask("q", Limit, Notice);
        _b.Card.Cards[0].Options[1].IsSelected = true;
        _b.Card.Cards[1].IsOtherSelected = true;
        _b.Card.Cards[1].OtherText = "寄信";
        _b.Withdraw("q");
        return Assert.Single(_b.Page.CancelledCards);
    }

    [Fact]
    [Trait("AC", "decision-card.cancelled")]
    public void CancelledQuestions_KeepTheAnswers_SayTheyWereNotSent_AndDoNotWait()
    {
        var card = Cancelled();

        Assert.Equal("這些問題已取消，你的回答沒有送出。", card.TitleText);
        Assert.Equal([("等多久算逾時？", "30 秒"), ("怎麼通知？", "寄信")], card.Answers.Select(a => (a.Question, a.Answer)));
        Assert.Empty(_b.Page.AgentCards);
        Assert.False(Assert.Single(WorkRows.Of(_b.Hub.State), r => r.WorkspaceId == "w1").IsWaiting);
    }

    [Fact]
    [Trait("AC", "decision-card.cancelled")]
    public void 複製我的回答_PutsEachQuestionWithItsAnswerOnTheClipboard()
    {
        Cancelled().CopyCommand.Execute(null);

        var text = _b.Clipboard.Text!;
        string[] parts = ["等多久算逾時？", "30 秒", "怎麼通知？", "寄信"];
        var places = parts.Select(p => text.IndexOf(p, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, places);
        Assert.Equal(places.Order(), places);
    }

    [Fact]
    [Trait("AC", "decision-card.cancelled")]
    public void TheNextQuestion_ShowsBesideTheCancelledCard_Until關閉()
    {
        Cancelled();

        _b.Ask("q2", Scope);
        Assert.Equal("q2", _b.Card.RequestId);
        var kept = Assert.Single(_b.Page.CancelledCards);

        kept.DismissCommand.Execute(null);
        Assert.Empty(_b.Page.CancelledCards);
        Assert.Equal("q2", _b.Card.RequestId);
    }

    [Fact]
    [Trait("AC", "decision-card.cancelled")]
    public void TheEndOfTheWorkspace_TakesTheCancelledCardWithIt()
    {
        Cancelled();

        _b.Hub.Apply(new WorkspaceEnded(DetailHarness.Repo, "w1", Now));

        Assert.Empty(_b.Hub.State.CancelledQuestions);
    }

    [Fact]
    [Trait("AC", "decision-card.cancelled")]
    public void OnlyQuestionsWithAnAnswer_StayWhenTheyAreCancelled()
    {
        _b.Ask("q1", Scope);
        _b.Withdraw("q1");
        Assert.Empty(_b.Page.CancelledCards);
        Assert.Empty(_b.Page.AgentCards);

        Cancelled();
    }

    // ---------- decision-card.spec-cards ----------

    // An entry in the settled format; its options are CSV and Excel.
    private static OpenView Formatted(string name, string cause = "格式還沒定。", string? after = null) =>
        new(name, "哪一種？", ["CSV", "Excel"], "1", "比較快。", null, after, null, new Dictionary<string, string>
        {
            ["cause"] = cause,
            ["tradeoffs"] = "1. 優點：快。缺點：醜。\n2. 優點：好看。缺點：慢。",
            ["if-wrong"] = "要重寫匯出。",
        });

    private WorkspaceDetailViewModel SpecPage(FakeConversations conversations, params OpenView[] open)
    {
        _b.H.Read("w1", Req(open), null);
        var page = new WorkspaceDetailViewModel(
            _b.Hub, _b.H.Details, _b.H.Navigation, _b.H.Folders, _b.H.Terminal, _b.Localizer, _b.H.Time, null, null, conversations, _b.H.Notifications);
        page.Open("w1");
        return page;
    }

    [Fact]
    [Trait("AC", "decision-card.spec-cards")]
    public void TheFiveStates_AreEachShown_WithTheContentOfAQuestionCard()
    {
        var page = SpecPage(
            new FakeConversations(), Formatted("open"), Formatted("picked"), Formatted("sent"), Formatted("locked", after: "open"));
        var answer = new CardAnswer(1, null);
        foreach (var slug in new[] { "picked", "sent" })
        {
            _b.Hub.Apply(new DraftAnswerSet("w1", slug, answer, Now));
        }

        _b.Hub.Apply(new DraftSent("w1", new Dictionary<string, CardAnswer> { ["sent"] = answer }, Now));
        var cards = page.OpenGroup!.Cards.ToDictionary(c => c.Slug);
        Assert.Equal("已送出，等 agent 收下", cards["sent"].StateText);

        // The turn that got the answer ends and the entry is still open.
        _b.Chat(new TurnCompleted(S, "success", false, "ok", 0.1m, 0.1m));
        Assert.Equal("agent 還沒收下你的答案：Excel（可以改選）", cards["sent"].StateText);
        Assert.Equal(("等你決定", "已選，待送出"), (cards["open"].StateText, cards["picked"].StateText));
        Assert.Equal((true, "等「open」回答後才能決定"), (cards["locked"].IsLocked, cards["locked"].LockedText));
        Assert.All(cards.Values, c =>
        {
            Assert.Equal(("格式還沒定。", 0), (c.Content.Cause, c.Content.Recommended));
            Assert.Equal(["快"], c.Content.Options[0].Pros);
            Assert.Equal(["醜"], c.Content.Options[0].Cons);
        });
    }

    [Fact]
    [Trait("AC", "decision-card.spec-cards")]
    public async Task APick_WaitsFor送出Review_WithoutACountdown()
    {
        var conversations = new FakeConversations();
        var page = SpecPage(conversations, Formatted("a"));
        var card = Assert.Single(page.OpenGroup!.Cards);
        Assert.Equal("CSV", card.Content.Options[0].Label);

        card.Options[1].IsSelected = true;
        _b.Pass(30);
        Assert.Equal("已選，待送出", card.StateText);
        Assert.Empty(conversations.Sent);

        page.Review.SubmitCommand.Execute(null);
        await page.Review.ConfirmSubmitCommand.ExecuteAsync(null);
        Assert.Contains("- a（哪一種？）：Excel", Assert.Single(conversations.Sent).Text, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("AC", "decision-card.spec-cards")]
    [InlineData("cause", "要先決定才能寫測試。")]
    [InlineData("tradeoffs", "1. 優點：小。缺點：舊。\n2. 優點：新。缺點：大。")]
    [InlineData("if-wrong", "只要改一行。")]
    public void AChangedField_ShowsAtOnce(string field, string value)
    {
        var entry = Formatted("a");
        var page = SpecPage(new FakeConversations(), entry);
        var changed = entry with { Fields = new Dictionary<string, string>(entry.Fields) { [field] = value } };

        _b.H.Read("w1", Req(changed), null);

        var content = Assert.Single(page.OpenGroup!.Cards).Content;
        var shown = string.Join("\n", [content.Cause, content.IfWrong, .. content.Options.SelectMany(o => o.Pros.Concat(o.Cons))]);
        var words = field == "tradeoffs" ? ["小", "舊", "新", "大"] : new[] { value.TrimEnd('。') };
        Assert.All(words, w => Assert.Contains(w, shown, StringComparison.Ordinal));
    }
}
