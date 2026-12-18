using System.Globalization;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The agent's waiting cards on the workshop's 概要 (workshop-answer-design): the session's question and permission
/// prompts under the banner, one click for one single-select question, the PR card's extras, the Merge card's two steps,
/// 到卡片, and the receipt after an answer.
/// </summary>
public sealed class DetailAgentCardsTests
{
    private static readonly Guid S = Guid.Parse("aaaaaaaa-3333-3333-3333-333333333333");
    private static readonly Guid Other = Guid.Parse("bbbbbbbb-3333-3333-3333-333333333333");

    private readonly DetailHarness _h = new();
    private readonly FakeChatPanel _chat = new();
    private readonly FakeLinkOpener _links = new();

    private readonly FakeArchiveReader _archive = new();

    private WorkspaceDetailViewModel OpenPage(string phase = "pr", IAgentSessions? sessions = null)
    {
        _h.List(Ws("w1", phase, AgentActivity.Waiting, Now), Ws("w2", phase));
        _h.Read("w1", ReqOnBase("develop"), Verify());
        _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        _h.Hub.Apply(new AgentSessionOpened(Other, "w2", "w2-lead", Now));
        _h.Hub.Apply(new MessageSent(S, "go", Now));
        var page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.TraditionalChinese), _h.Time, _chat,
            null, null, _h.Notifications, _h.Motion, _archive, null, _links, null, sessions ?? _h.Sessions);
        page.Open("w1");
        return page;
    }

    private static ReqView ReqOnBase(string baseBranch) =>
        Req() with { Frontmatter = new Dictionary<string, string> { ["base"] = baseBranch } };

    private void Ask(PermissionAsked ask) => _h.Hub.Apply(new PermissionRequested(ask, Now));

    private void Resolve(string requestId, PermissionAnswer? answer) =>
        _h.Hub.Apply(new PermissionResolved(requestId, Now.AddMinutes(5)) { Answer = answer });

    private static QuestionItemViewModel Question(WorkspaceDetailViewModel page) =>
        Assert.IsType<QuestionItemViewModel>(Assert.Single(page.AgentCards));

    private PermissionAsked MergeCard(string requestId = "m1") =>
        Card(S, requestId, "Merge", "Merge feat/w1 into develop now?", "合併", "先不要");

    private PermissionAsked OneQuestion(string requestId = "q1") =>
        Card(S, requestId, "範圍", "Which scope?", "小", "大");

    // ---------- answer.detail-cards ----------

    [Fact]
    [Trait("AC", "answer.detail-cards")]
    public void TheSessionsQuestion_AndPermission_ShowOldestFirst_AndOtherWorkspacesNever()
    {
        var page = OpenPage();
        Ask(InboxHub.Ask(Other, "o1", "git status", PermissionRisk.Normal));
        Ask(ChatPanelAskTests.Question(S, "q"));
        Ask(InboxHub.Ask(S, "p", "git push origin --delete feat/w1", PermissionRisk.Risky, new GuardFinding("git-push-delete", "deletes a remote branch")));

        Assert.Equal(["q", "p"], page.AgentCards.Select(c => c switch
        {
            QuestionItemViewModel q => q.RequestId,
            PermissionItemViewModel p => p.RequestId,
            _ => "?",
        }));
        var permission = Assert.IsType<PermissionItemViewModel>(page.AgentCards[1]);
        Assert.True(permission.IsWarning);
        Assert.True(permission.IsDenyDefault);
        Assert.Null(permission.AllowSessionLabel);
        Assert.Equal("git push origin --delete feat/w1", permission.CommandText);
    }

    [Fact]
    [Trait("AC", "answer.detail-cards")]
    public void TheCardsOptions_CarryTheDetailAutomationIds()
    {
        var page = OpenPage();
        Ask(ChatPanelAskTests.Question(S, "q"));

        var card = Question(page);
        Assert.Equal(["DetailQuestionOption-q-0-0", "DetailQuestionOption-q-0-1"], card.Cards[0].Options.Select(o => o.AutomationId));
    }

    [Fact]
    [Trait("AC", "answer.detail-cards")]
    public void AResolvedPrompt_LeavesWhereverItWasAnswered()
    {
        var page = OpenPage();
        Ask(InboxHub.Ask(S, "p", "git push", PermissionRisk.Normal));
        Assert.Single(page.AgentCards);

        Resolve("p", PermissionAnswer.AllowOnce);

        Assert.Empty(page.AgentCards);
    }

    [Fact]
    [Trait("AC", "answer.detail-cards")]
    public void AFinishedWorkshop_ShowsNoCards()
    {
        var page = OpenPage();
        Ask(OneQuestion());
        var task = new ArchivedTask("w1", "Title w1", "feat", "merged", Now.AddHours(-2), Now, null, null, "feat/w1");
        _archive.Details["w1"] = new ArchivedTaskDetail(task, Req(), null);

        page.OpenFinished("w1");

        Assert.Empty(page.AgentCards);
        Assert.Null(page.Receipt);
    }

    // ---------- answer.one-click ----------

    [Fact]
    [Trait("AC", "answer.one-click")]
    public void OneSingleSelectQuestion_SendsOnItsPick()
    {
        var page = OpenPage();
        Ask(OneQuestion());

        Question(page).Cards[0].Options[1].IsSelected = true;

        var (requestId, answer) = Assert.Single(_h.Sessions.Answers);
        Assert.Equal("q1", requestId);
        Assert.Equal(new Dictionary<string, string> { ["Which scope?"] = "大" }, answer.Answers);
        Assert.False(answer.ByApp);
    }

    [Fact]
    [Trait("AC", "answer.one-click")]
    public void TwoQuestions_WaitFor送出回答()
    {
        var page = OpenPage();
        Ask(ChatPanelAskTests.Question(S, "q"));
        var card = Question(page);

        card.Cards[0].Options[1].IsSelected = true;
        card.Cards[1].Options[0].IsSelected = true;
        Assert.Empty(_h.Sessions.Answers);

        card.SendCommand.Execute(null);
        Assert.Single(_h.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "answer.one-click")]
    public void 其他_WaitsFor送出回答()
    {
        var page = OpenPage();
        Ask(OneQuestion());
        var card = Question(page);

        card.Cards[0].IsOtherSelected = true;
        card.Cards[0].OtherText = "中";
        Assert.Empty(_h.Sessions.Answers);

        card.SendCommand.Execute(null);
        Assert.Equal(new Dictionary<string, string> { ["Which scope?"] = "中" }, Assert.Single(_h.Sessions.Answers).Answer.Answers);
    }

    [Fact]
    [Trait("AC", "answer.one-click")]
    public void TheInbox_KeepsIts送出回答_ForTheSameQuestion()
    {
        Ask(OneQuestion());
        var item = new QuestionItemViewModel(
            new PermissionItem(Assert.Single(_h.Hub.State.Permissions), "w1"), _h.Sessions, new Localizer(AppLocale.TraditionalChinese));

        item.Cards[0].Options[1].IsSelected = true;

        Assert.Empty(_h.Sessions.Answers);
    }

    // ---------- answer.merge-two-step ----------

    [Fact]
    [Trait("AC", "answer.merge-two-step")]
    public void MergeOption1_OpensTheConfirm_AndSendsNothing()
    {
        var page = OpenPage();
        Ask(MergeCard());
        var card = Question(page);

        Assert.Equal("class A · 兩步", card.Cards[0].Options[0].ClassAText);
        Assert.Null(card.Cards[0].Options[1].ClassAText);

        card.Cards[0].Options[0].IsSelected = true;

        Assert.True(card.IsConfirming);
        Assert.Equal("確定合併到 develop", card.ConfirmText);
        Assert.Empty(_h.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "answer.merge-two-step")]
    public void 返回_ClosesTheConfirm_ThenTheConfirmSendsOption1Once()
    {
        var page = OpenPage();
        Ask(MergeCard());
        var card = Question(page);

        card.Cards[0].Options[0].IsSelected = true;
        card.ConfirmBackCommand.Execute(null);
        Assert.False(card.IsConfirming);
        Assert.False(card.Cards[0].Options[0].IsSelected);
        Assert.Empty(_h.Sessions.Answers);

        card.Cards[0].Options[0].IsSelected = true;
        card.ConfirmCommand.Execute(null);

        var (requestId, answer) = Assert.Single(_h.Sessions.Answers);
        Assert.Equal("m1", requestId);
        Assert.Equal(new Dictionary<string, string> { ["Merge feat/w1 into develop now?"] = "合併" }, answer.Answers);
    }

    [Fact]
    [Trait("AC", "answer.merge-two-step")]
    public void MergeOption2_SendsAtOnce()
    {
        var page = OpenPage();
        Ask(MergeCard());
        var card = Question(page);

        card.Cards[0].Options[1].IsSelected = true;

        Assert.False(card.IsConfirming);
        Assert.Equal(new Dictionary<string, string> { ["Merge feat/w1 into develop now?"] = "先不要" }, Assert.Single(_h.Sessions.Answers).Answer.Answers);
    }

    // ---------- answer.pr-extra ----------

    [Fact]
    [Trait("AC", "answer.pr-extra")]
    public void ThePrCard_OpensItsLink_AndSaysTheAppAnswersIt()
    {
        var page = OpenPage();
        Ask(PrCardAsk(S, "pr1"));
        var card = Question(page);

        Assert.Equal("開啟 PR #41 ↗", card.OpenPrText);
        Assert.Equal("在 GitHub 合併後不用回來點：app 看到合併，會替你選「已合併，結案」。", card.AutoNoteText);

        card.OpenPrCommand.Execute(null);

        Assert.Equal(["https://github.com/o/r/pull/41"], _links.Opened);
        Assert.Empty(_h.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "answer.pr-extra")]
    public void APlainCard_HasNoPrExtras()
    {
        var page = OpenPage();
        Ask(OneQuestion());
        var card = Question(page);

        Assert.Null(card.OpenPrText);
        Assert.Null(card.AutoNoteText);
        Assert.Null(card.ConfirmText);
    }

    // ---------- answer.banner-to-card ----------

    [Theory]
    [Trait("AC", "answer.banner-to-card")]
    [InlineData(true)]
    [InlineData(false)]
    public void 到卡片_FromAnyTab_Selects概要_AndAsksForTheCard(bool question)
    {
        var page = OpenPage();
        Ask(question ? OneQuestion("r") : InboxHub.Ask(S, "r", "git push", PermissionRisk.Normal));
        List<string> focused = [];
        page.FocusCardRequested += (_, requestId) => focused.Add(requestId);
        page.SelectedTab = DetailTab.Spec;

        Assert.Equal("到卡片", page.Banner!.ActionText);
        page.RunBannerActionCommand.Execute(null);

        Assert.Equal(DetailTab.Summary, page.SelectedTab);
        Assert.Equal(["r"], focused);
        Assert.Empty(_chat.Shown);
    }

    [Fact]
    [Trait("AC", "answer.banner-to-card")]
    public void AWorkingSession_Keeps看對話()
    {
        var page = OpenPage();

        Assert.Equal("看對話", page.Banner!.ActionText);
        page.RunBannerActionCommand.Execute(null);
        Assert.Equal([("w1", ChatFocus.None)], _chat.Shown);
    }

    // ---------- answer.receipt ----------

    [Fact]
    [Trait("AC", "answer.receipt")]
    public void TheDevelopersAnswer_LeavesA你回答了Receipt()
    {
        var page = OpenPage();
        Ask(PrCardAsk(S, "pr1"));

        Resolve("pr1", PermissionAnswer.Answered(new Dictionary<string, string> { [PrQuestion] = "要再改" }));

        Assert.Empty(page.AgentCards);
        var receipt = Assert.IsType<ReceiptViewModel>(page.Receipt);
        Assert.Equal(("pr1", "你回答了", false), (receipt.RequestId, receipt.TitleText, receipt.ByApp));
        Assert.Equal(["PR → 要再改"], receipt.Lines);
        Assert.Null(receipt.MergeText);
    }

    [Fact]
    [Trait("AC", "answer.receipt")]
    public void TheAppsAnswer_SaysWhenItSawTheMerge()
    {
        var page = OpenPage();
        Ask(PrCardAsk(S, "pr1"));

        Resolve("pr1", PermissionAnswer.Answered(new Dictionary<string, string> { [PrQuestion] = "已合併，結案" }) with { ByApp = true });

        var receipt = Assert.IsType<ReceiptViewModel>(page.Receipt);
        Assert.Equal(("app 已替你回答 PR 卡", true), (receipt.TitleText, receipt.ByApp));
        Assert.Equal(["PR → 已合併，結案"], receipt.Lines);
        var time = TimeZoneInfo.ConvertTime(Now.AddMinutes(5), _h.Time.LocalTimeZone).ToString("HH:mm", CultureInfo.InvariantCulture);
        Assert.Equal($"{time} 看到 PR #41 已合併進 develop。agent 會自己再確認一次，然後收尾。", receipt.MergeText);
    }

    [Fact]
    [Trait("AC", "answer.receipt")]
    public void TheNextPrompt_ReplacesTheReceipt()
    {
        var page = OpenPage();
        Ask(OneQuestion("q1"));
        Resolve("q1", PermissionAnswer.Answered(new Dictionary<string, string> { ["Which scope?"] = "小" }));
        Assert.NotNull(page.Receipt);

        Ask(InboxHub.Ask(S, "p", "git push", PermissionRisk.Normal));

        Assert.Null(page.Receipt);
        Assert.Single(page.AgentCards);
    }

    [Fact]
    [Trait("AC", "answer.receipt")]
    public void AWithdrawnQuestion_OrAnAnsweredPermission_LeaveNoReceipt()
    {
        var page = OpenPage();
        Ask(OneQuestion("q1"));
        Resolve("q1", null);
        Assert.Null(page.Receipt);

        Ask(InboxHub.Ask(S, "p", "git push", PermissionRisk.Normal));
        Resolve("p", PermissionAnswer.AllowOnce);
        Assert.Null(page.Receipt);
    }

    [Fact]
    [Trait("AC", "answer.receipt")]
    public void ARefusedSend_SaysSoUnderTheCard()
    {
        var page = OpenPage(sessions: new RefusingSessions());
        Ask(OneQuestion());
        var card = Question(page);

        card.Cards[0].Options[0].IsSelected = true;

        Assert.StartsWith("無法送出：", card.SendErrorText, StringComparison.Ordinal);
    }

    // A broker that has no such request any more: every answer is refused.
    private sealed class RefusingSessions : IAgentSessions
    {
        public Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public bool AnswerPermission(string requestId, PermissionAnswer answer) => false;

        public Task EndWorkspaceSessionAsync(string workspaceId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
