using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.InboxHub;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// Answering the Open cards of the 規格 tab: a pick is a draft, 送出 review sends every answer to the app's agent as one
/// message, and the cards say what was sent (open-cards-in-review). The page has w4 with Open a, b, and c after b.
/// </summary>
public sealed class SpecTabAnswersTests
{
    private static readonly Guid S4 = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private readonly DetailHarness _h = new();
    private readonly InboxHub _fixture = new();
    private readonly FakeConversations _conversations = new();
    private readonly FakeChatPanel _chat = new();

    private ForgeHub Hub => _fixture.Hub;

    private WorkspaceDetailViewModel Page(AppLocale locale = AppLocale.TraditionalChinese)
    {
        var page = new WorkspaceDetailViewModel(
            Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(locale), _h.Time, _chat, null, _conversations, _h.Notifications);
        page.Open(W4.Id);
        return page;
    }

    // Without an app session a terminal's or Claude Code Desktop's agent works in w4 (answerable-rule).
    private void Workspace(bool session = true)
    {
        _fixture.OpenRepository();
        _fixture.List(W4);
        _fixture.Read(W4, Req(CardA, CardB, CardC));
        if (session)
        {
            Hub.Apply(new AgentSessionOpened(S4, W4.Id, W4.Id + "-lead", Now));
        }
    }

    private static DecisionGroupViewModel Group(WorkspaceDetailViewModel page) => Assert.IsType<DecisionGroupViewModel>(page.OpenGroup);

    private static DecisionCardViewModel Card(WorkspaceDetailViewModel page, string slug) => Assert.Single(Group(page).Cards, c => c.Slug == slug);

    // a: the second option; b: 其他 "45 s".
    private static void AnswerAB(WorkspaceDetailViewModel page)
    {
        Card(page, "a").Options[1].IsSelected = true;
        Card(page, "b").IsOtherSelected = true;
        Card(page, "b").OtherText = "45 s";
    }

    private static async Task Submit(WorkspaceDetailViewModel page)
    {
        page.Review.SubmitCommand.Execute(null);
        await page.Review.ConfirmSubmitCommand.ExecuteAsync(null);
    }

    [Fact]
    [Trait("AC", "inbox.cards")]
    public void PickingOther_ShowsTheTextBox_AndTheTextGoesToTheDraft()
    {
        Workspace();
        var page = Page();

        Card(page, "b").IsOtherSelected = true;
        Assert.True(Card(page, "b").IsOtherSelected);
        Card(page, "b").OtherText = "45 s";

        Assert.Equal(new CardAnswer(null, "45 s"), Hub.State.Drafts[W4.Id].Answers["b"]);
        Assert.Equal("45 s", Card(page, "b").OtherText);
    }

    [Fact]
    [Trait("AC", "inbox.cards")]
    public void EntriesMovedToDecisions_LeaveTheTab()
    {
        Workspace();
        var page = Page();

        _fixture.Read(W4, Req(CardB, CardC));
        Assert.Equal(["b", "c"], Group(page).Cards.Select(c => c.Slug));

        _fixture.Read(W4, Req());
        Assert.Null(page.OpenGroup);
    }

    [Theory]
    [Trait("AC", "inbox.card-answerable")]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void AStoppedOrFailedAppSession_StillAnswers(bool stopped, int exitCode)
    {
        Workspace();
        Hub.Apply(new AgentSessionEnded(S4, stopped, exitCode, stopped ? null : "boom", Now));
        var page = Page();

        Assert.True(Group(page).IsAnswerable);
        Card(page, "a").Options[1].IsSelected = true;
        Assert.True(page.Review.SubmitCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "inbox.card-answerable")]
    public void AnAppSessionStarting_MakesTheCardsAnswerable_WithoutAPageChange()
    {
        Workspace(session: false);
        var page = Page();
        Assert.False(Group(page).IsAnswerable);

        Hub.Apply(new AgentSessionOpened(S4, W4.Id, W4.Id + "-lead", Now));

        Assert.True(Group(page).IsAnswerable);
        Assert.Null(Group(page).ReadOnlyText);
        Assert.Equal([false, false, true], Group(page).Cards.Select(c => c.IsReadOnly));
    }

    [Fact]
    [Trait("AC", "inbox.card-send")]
    public void NothingPicked_CannotBeSubmitted_TwoPicked_CountsTwo()
    {
        Workspace();
        var page = Page();
        Assert.Equal((0, false), (page.Review.AnswerCount, page.Review.SubmitCommand.CanExecute(null)));

        AnswerAB(page);

        Assert.Equal((2, "2 個回答", true), (page.Review.AnswerCount, page.Review.DraftCountText, page.Review.SubmitCommand.CanExecute(null)));
    }

    [Theory]
    [Trait("AC", "inbox.card-send")]
    [InlineData(AppLocale.TraditionalChinese, "Open 的回答：\n- a（裝置離線要怎麼判斷？）：驅動程式發出的斷線事件\n- b（多久沒有心跳算離線？）：45 s\n")]
    [InlineData(AppLocale.English, "Answers to Open:\n- a (裝置離線要怎麼判斷？): 驅動程式發出的斷線事件\n- b (多久沒有心跳算離線？): 45 s\n")]
    public async Task Submit_GivesTheAppAgentOneMessage_WithEachQuestionAndAnswer(AppLocale locale, string lines)
    {
        Workspace();
        var page = Page(locale);
        AnswerAB(page);

        await Submit(page);

        var (workspace, text) = Assert.Single(_conversations.Sent);
        Assert.Equal(W4.Id, workspace);
        Assert.Contains(lines, text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "inbox.card-send")]
    public async Task WhileTheSendRuns_TheBarSaysSending_AndNothingElseCanBeSent()
    {
        Workspace();
        var page = Page();
        AnswerAB(page);
        _conversations.SendGate = new TaskCompletionSource<bool>();

        var sending = Submit(page);

        Assert.Equal(("送出中…", false), (page.Review.StatusText, page.Review.SubmitCommand.CanExecute(null)));
        _conversations.SendGate.SetResult(true);
        await sending;
        Assert.False(page.Review.IsSending);
    }

    [Fact]
    [Trait("AC", "inbox.card-send")]
    public async Task ASentAnswer_SaysSoWithShowConversation_AndThePageStays()
    {
        Workspace();
        var page = Page();
        AnswerAB(page);

        await Submit(page);

        var (message, label, action) = Assert.Single(_h.Notifications.WithAction);
        Assert.Equal(("review 已送出給 agent", "看對話"), (message, label));
        Assert.Empty(_chat.Shown);
        action();
        Assert.Equal([(W4.Id, ChatFocus.End)], _chat.Shown);
    }

    [Fact]
    [Trait("AC", "inbox.card-sent")]
    public async Task AfterTheSend_TheCardsReadSent_ThePicksStay_AndTheButtonWaitsForAChange()
    {
        Workspace();
        var page = Page();
        AnswerAB(page);

        await Submit(page);

        // Also on a page that opens later.
        foreach (var shown in new[] { page, Page() })
        {
            Assert.Equal(["已送出", "已送出", "等你決定"], Group(shown).Cards.Select(c => c.StateText));
            Assert.True(Card(shown, "a").Options[1].IsSelected);
            Assert.Equal("45 s", Card(shown, "b").OtherText);
            Assert.False(shown.Review.SubmitCommand.CanExecute(null));
        }
    }

    [Fact]
    [Trait("AC", "inbox.card-sent")]
    public async Task AChangedPick_ReadsPickedAgain_AndTheNextSendSendsEveryAnswer()
    {
        Workspace();
        var page = Page();
        AnswerAB(page);
        await Submit(page);

        Card(page, "b").OtherText = "60 s";

        Assert.Equal(["已送出", "已選，待送出", "等你決定"], Group(page).Cards.Select(c => c.StateText));
        Assert.True(page.Review.SubmitCommand.CanExecute(null));

        await Submit(page);

        Assert.Equal(2, _conversations.Sent.Count);
        Assert.Contains(
            "\n- a（裝置離線要怎麼判斷？）：驅動程式發出的斷線事件\n- b（多久沒有心跳算離線？）：60 s\n",
            _conversations.Sent[^1].Text,
            StringComparison.Ordinal);
    }

    [Theory]
    [Trait("AC", "inbox.card-send-failed")]
    [InlineData(true, "boom")]
    [InlineData(false, "agent 沒有收到訊息")]
    public async Task AFailedSend_SaysWhy_ThePicksStay_AndTheNextSendThatWorksClearsIt(bool agentFailed, string reason)
    {
        Workspace();
        if (agentFailed)
        {
            Hub.Apply(new AgentSessionEnded(S4, false, 1, "starting claude\nboom", Now));
        }

        var page = Page();
        AnswerAB(page);
        _conversations.Result = false;

        await Submit(page);

        Assert.Equal($"review 沒送出：{reason}。留言和回答都還是草稿，沒有遺失。", page.Review.ErrorText);
        Assert.Empty(_h.Notifications.WithAction);
        Assert.Equal(["已選，待送出", "已選，待送出", "等你決定"], Group(page).Cards.Select(c => c.StateText));
        Assert.True(Card(page, "a").Options[1].IsSelected);
        Assert.Equal("45 s", Card(page, "b").OtherText);

        _conversations.Result = true;
        await page.Review.RetryCommand.ExecuteAsync(null);

        Assert.Null(page.Review.ErrorText);
        Assert.Equal(["已送出", "已送出", "等你決定"], Group(page).Cards.Select(c => c.StateText));
    }

    // send-beside-terminal: the app's session stopped and the list says w4 runs, so a terminal's agent is at work.
    private async Task<WorkspaceDetailViewModel> SubmitBesideATerminal()
    {
        Workspace();
        Hub.Apply(new AgentSessionEnded(S4, true, 0, null, Now));
        _fixture.List(W4 with { Activity = AgentActivity.Running, ActivityUpdatedAt = Now.AddMinutes(1) });
        var page = Page();
        Card(page, "a").Options[1].IsSelected = true;
        await Submit(page);
        return page;
    }

    [Fact]
    [Trait("AC", "inbox.card-send-confirm")]
    public async Task BesideATerminalsAgent_SubmitAsksFirst_AndCancelSendsNothing()
    {
        var page = await SubmitBesideATerminal();

        Assert.Empty(_conversations.Sent);
        Assert.True(page.Review.IsConfirming);
        Assert.Equal("終端機裡已有 agent 在這個工作區工作，仍要再啟動一個？", page.Review.ConfirmText);
        Assert.Equal(("仍要送出", "取消"), (page.Review.Texts.ConfirmSend, page.Review.Texts.ConfirmCancel));

        page.Review.CancelConfirmCommand.Execute(null);

        Assert.False(page.Review.IsConfirming);
        Assert.Empty(_conversations.Sent);
    }

    [Fact]
    [Trait("AC", "inbox.card-send-confirm")]
    public async Task SendAnyway_SendsOnce()
    {
        var page = await SubmitBesideATerminal();

        await page.Review.ConfirmSendCommand.ExecuteAsync(null);

        Assert.False(page.Review.IsConfirming);
        Assert.Single(_conversations.Sent);
    }

    [Fact]
    [Trait("AC", "inbox.card-send-confirm")]
    public async Task NoTerminalAgent_SendsAtOnce()
    {
        Workspace();
        var page = Page();
        Card(page, "a").Options[1].IsSelected = true;

        await Submit(page);

        Assert.False(page.Review.IsConfirming);
        Assert.Single(_conversations.Sent);
    }
}
