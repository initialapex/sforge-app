using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.InboxHub;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The inbox page (screen C): sections, items, and what their buttons do.</summary>
public sealed class InboxViewModelTests
{
    // inbox.card-*: the app's session in w4.
    private static readonly Guid S4 = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private const string Header = "我對 20261209-device-refresh 的 Open 問題的回答（請寫進 Decisions，by: developer）：";

    private readonly FakeTimeProvider _time = new(Now);
    private readonly InboxHub _fixture = new();
    private readonly FakeAgentSessions _sessions = new();
    private readonly FakeWorkspaceCloser _closer = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly FakeNotifications _notifications = new();
    private readonly FakeFolderOpener _folders = new();
    private readonly FakeConversations _conversations = new();
    private readonly FakeChatPanel _chat = new();

    private ForgeHub Hub => _fixture.Hub;

    private InboxViewModel Create(AppLocale locale = AppLocale.TraditionalChinese) =>
        new(Hub, _sessions, _closer, _clipboard, _notifications, _folders, new Localizer(locale), _time, _chat, _conversations);

    private static InboxSectionViewModel Section(InboxViewModel page, string key) => Assert.Single(page.Sections, s => s.Key == key);

    private static IEnumerable<T> Items<T>(InboxViewModel page)
        where T : InboxItemViewModel => page.Sections.SelectMany(s => s.Items).OfType<T>();

    private static PermissionItemViewModel Permission(InboxViewModel page, string requestId) =>
        Assert.Single(Items<PermissionItemViewModel>(page), p => p.RequestId == requestId);

    private static DecisionGroupViewModel Group(InboxViewModel page, string workspaceId) =>
        Assert.Single(Items<DecisionGroupViewModel>(page), g => g.WorkspaceId == workspaceId);

    private static DecisionCardViewModel Card(InboxViewModel page, string slug) =>
        Assert.Single(Group(page, W4.Id).Cards, c => c.Slug == slug);

    // The page of inbox.cards: w4 alone, with Open a, b, and c after b, and the app's session S4 running there
    // (answerable-rule: without it the cards are read-only).
    private void CardsHub()
    {
        _fixture.OpenRepository();
        _fixture.List(W4);
        _fixture.Read(W4, Req(CardA, CardB, CardC));
        Hub.Apply(new AgentSessionOpened(S4, W4.Id, W4.Id + "-lead", Now));
    }

    // w4 as in CardsHub but without an app session: a terminal's or Claude Code Desktop's agent works there.
    private void ReadOnlyHub()
    {
        _fixture.OpenRepository();
        _fixture.List(W4);
        _fixture.Read(W4, Req(CardA, CardB, CardC));
    }

    // a: the second option; b: 其他 "45 s".
    private static void AnswerAB(InboxViewModel page)
    {
        Card(page, "a").Options[1].IsSelected = true;
        Card(page, "b").IsOtherSelected = true;
        Card(page, "b").OtherText = "45 s";
    }

    // The developer's clock reads UTC+8, like Now.
    private void TaipeiClock(DateTimeOffset at)
    {
        _time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8"));
        _time.SetUtcNow(at);
    }

    [Fact]
    [Trait("AC", "inbox.sections")]
    public void Sections_InOrder_WithTitlesAndCounts()
    {
        _fixture.Sections();

        var page = Create();

        Assert.Equal(["stops", "decide", "verify", "close"], page.Sections.Select(s => s.Key));
        Assert.Equal(["agent 停下來了", "要你決定", "要你驗收", "可以收尾"], page.Sections.Select(s => s.Title));
        Assert.Equal([4, 3, 1, 1], page.Sections.Select(s => s.Count));
        Assert.False(page.IsEmpty);
        Assert.False(page.IsLoading);
    }

    [Fact]
    [Trait("AC", "inbox.sections")]
    public void Sections_HoldTheirItems()
    {
        _fixture.Sections();

        var page = Create();

        var stops = Section(page, "stops").Items;
        Assert.Equal("p1", Assert.IsType<PermissionItemViewModel>(stops[0]).RequestId);
        Assert.Equal("p2", Assert.IsType<PermissionItemViewModel>(stops[1]).RequestId);
        Assert.Equal(S2, Assert.IsType<FailedItemViewModel>(stops[2]).SessionId);
        Assert.Equal(W3.Id, Assert.IsType<TerminalItemViewModel>(stops[3]).WorkspaceId);
        Assert.Equal(4, stops.Count);

        var decide = Section(page, "decide").Items.Cast<DecisionGroupViewModel>().ToList();
        Assert.Equal([W4.Id, W7.Id], decide.Select(g => g.WorkspaceId));
        Assert.Equal(["a", "b"], decide[0].Cards.Select(c => c.Slug));
        Assert.Equal(["q"], decide[1].Cards.Select(c => c.Slug));

        Assert.Equal(W5.Id, Assert.Single(Section(page, "verify").Items).WorkspaceId);
        Assert.Equal(W6.Id, Assert.Single(Section(page, "close").Items).WorkspaceId);
    }

    [Fact]
    [Trait("AC", "inbox.sections")]
    public void OnlyTheTerminalWaitLeft_OnlyTheStopsSection()
    {
        _fixture.OpenRepository();
        _fixture.List(W3);
        _fixture.Read(W3);

        var page = Create();

        var section = Assert.Single(page.Sections);
        Assert.Equal("stops", section.Key);
        Assert.Equal("agent 停下來了", section.Title);
        Assert.Equal(1, section.Count);
        Assert.False(page.IsEmpty);
    }

    [Fact]
    [Trait("AC", "inbox.sections")]
    public void NothingWaits_NoSection_AndTheEmptyText()
    {
        var idle = Ws("20261211-idle", "implement", AgentActivity.Idle, null);
        _fixture.OpenRepository();
        _fixture.List(idle);
        _fixture.Read(idle);

        var page = Create();

        Assert.Empty(page.Sections);
        Assert.True(page.IsEmpty);
        Assert.False(page.IsLoading);
        Assert.Equal("沒有要你處理的事。agent 有需要時會出現在這裡。", page.EmptyText);
    }

    [Fact]
    [Trait("AC", "inbox.sections")]
    public void English_SectionTitles_AndTheEmptyText()
    {
        _fixture.Sections();

        var page = Create(AppLocale.English);

        Assert.Equal(["Agent stopped", "Needs your decision", "Needs your check", "Ready to close"], page.Sections.Select(s => s.Title));
        Assert.Equal("Nothing needs you. When an agent needs you, it shows up here.", page.EmptyText);
    }

    [Fact]
    [Trait("AC", "inbox.permission-card")]
    public void RiskyPermission_WarnsAndDefaultsToDeny()
    {
        _fixture.Sections();

        var p1 = Permission(Create(), "p1");

        Assert.Equal("有風險的指令，等你允許", p1.KindText);
        Assert.True(p1.IsWarning);
        Assert.Equal("git push --force origin feat/x", p1.CommandText);
        Assert.Equal("sforge guard：Force push rewrites history.", p1.ReasonText);
        Assert.Equal("仍要允許一次", p1.AllowLabel);
        Assert.Equal("拒絕…", p1.DenyLabel);
        Assert.True(p1.IsDenyDefault);
        Assert.False(p1.IsAllowDefault);
    }

    [Fact]
    [Trait("AC", "inbox.permission-card")]
    public void NormalPermission_DefaultsToAllowOnce()
    {
        _fixture.Sections();

        var p2 = Permission(Create(), "p2");

        Assert.Equal("等你允許", p2.KindText);
        Assert.False(p2.IsWarning);
        Assert.Equal("dotnet add package X", p2.CommandText);
        Assert.Equal("拒絕…", p2.DenyLabel);
        Assert.Equal("允許一次", p2.AllowLabel);
        Assert.True(p2.IsAllowDefault);
        Assert.False(p2.IsDenyDefault);
    }

    [Fact]
    [Trait("AC", "inbox.permission-card")]
    public void Deny_OpensTheReasonBox_ConfirmAnswersDenyWithTheText()
    {
        _fixture.Sections();
        var p2 = Permission(Create(), "p2");

        p2.DenyCommand.Execute(null);

        Assert.True(p2.IsDenying);
        Assert.Equal("拒絕原因（選填，會告訴 agent）", p2.DenyPlaceholder);
        Assert.Equal("取消", p2.DenyCancelLabel);
        Assert.Equal("確定拒絕", p2.DenyConfirmLabel);
        Assert.Empty(_sessions.Answers);

        p2.DenyReason = "use CsvHelper 30";
        p2.DenyConfirmCommand.Execute(null);

        Assert.Equal([("p2", PermissionAnswer.Deny("use CsvHelper 30"))], _sessions.Answers);
    }

    [Fact]
    [Trait("AC", "inbox.permission-card")]
    public void DenyCancel_ClosesTheBox_WithoutAnAnswer()
    {
        _fixture.Sections();
        var p2 = Permission(Create(), "p2");

        p2.DenyCommand.Execute(null);
        p2.DenyCancelCommand.Execute(null);

        Assert.False(p2.IsDenying);
        Assert.Empty(_sessions.Answers);
    }

    [Fact]
    [Trait("AC", "inbox.permission-card")]
    public void AllowOnce_Answers_AndTheResolvedItemIsGone()
    {
        _fixture.Sections();
        var page = Create();

        Permission(page, "p2").AllowCommand.Execute(null);

        Assert.Equal([("p2", PermissionAnswer.AllowOnce)], _sessions.Answers);
        Hub.Apply(new PermissionResolved("p2", Now));
        Assert.DoesNotContain(Items<PermissionItemViewModel>(page), p => p.RequestId == "p2");
        Assert.Single(Items<PermissionItemViewModel>(page), p => p.RequestId == "p1");
    }

    [Fact]
    [Trait("AC", "inbox.failed-card")]
    public void FailedSession_ReadsTheExitCode_WithRestartTheDefault()
    {
        _fixture.Sections();

        var failed = Assert.Single(Items<FailedItemViewModel>(Create()));

        Assert.Equal(S2, failed.SessionId);
        Assert.Equal(W2.Id, failed.WorkspaceId);
        Assert.Equal("執行失敗", failed.TitleText);
        Assert.Equal("agent 的工作階段意外結束（exit code 1）。", failed.DetailText);
        Assert.True(failed.IsWarning);
        Assert.Equal("看記錄", failed.LogLabel);
        Assert.Equal("重新啟動 agent", failed.RestartLabel);
        Assert.True(failed.IsRestartDefault);
        Assert.Equal("boom", failed.LogText);
    }

    [Fact]
    [Trait("AC", "inbox.failed-card")]
    public async Task Restart_RestartsTheSession_AndTheRunningSessionLeavesTheInbox()
    {
        _fixture.Sections();
        var page = Create();

        await Assert.Single(Items<FailedItemViewModel>(page)).RestartCommand.ExecuteAsync(null);

        Assert.Equal([S2], _sessions.Restarts);
        Hub.Apply(new AgentSessionOpened(S2, W2.Id, W2.Id + "-lead", Now));
        Assert.Empty(Items<FailedItemViewModel>(page));
    }

    [Fact]
    [Trait("AC", "inbox.terminal-wait")]
    public void TerminalWait_ReadsTheTimeAndTheText()
    {
        _fixture.Sections();

        var terminal = Assert.Single(Items<TerminalItemViewModel>(Create()));

        Assert.Equal(W3.Id, terminal.WorkspaceId);
        Assert.Equal("agent 在終端機等你", terminal.TitleText);
        Assert.Equal("最後更新 8 分鐘前", terminal.TimeText);
        Assert.Equal("這個 session 是在終端機啟動的，app 不知道它在等什麼，也不能替它回答。請到那個終端機回應。", terminal.Text);
        Assert.Equal("開啟工作區資料夾", terminal.OpenFolderLabel);
    }

    [Fact]
    [Trait("AC", "inbox.terminal-wait")]
    public void OpenFolder_OpensTheWorktreeInExplorer()
    {
        _fixture.Sections();

        Assert.Single(Items<TerminalItemViewModel>(Create())).OpenFolderCommand.Execute(null);

        Assert.Equal([W3.Path], _folders.Opened);
    }

    [Fact]
    [Trait("AC", "inbox.terminal-wait")]
    public void RunningAgain_TheWaitIsGone()
    {
        _fixture.OpenRepository();
        _fixture.List(W3);
        _fixture.Read(W3);
        var page = Create();
        Assert.Single(Items<TerminalItemViewModel>(page));

        _fixture.List(W3 with { Activity = AgentActivity.Running });

        Assert.Empty(Items<TerminalItemViewModel>(page));
    }

    [Fact]
    [Trait("AC", "inbox.cards")]
    public void GroupHeader_TitlePhaseAndCount_CardsAAndBOnly()
    {
        CardsHub();

        var group = Group(Create(), W4.Id);

        Assert.Equal("裝置重新連線後清單沒有更新", group.WorkspaceTitle);
        Assert.Equal("spec", group.PhaseText);
        Assert.Equal("2 題等你決定", group.CountText);
        Assert.Equal(["a", "b"], group.Cards.Select(c => c.Slug));
    }

    [Fact]
    [Trait("AC", "inbox.cards")]
    public void Card_ShowsQuestionOptionsWithTheRecommendationOtherAndWhy()
    {
        CardsHub();

        var a = Card(Create(), "a");

        Assert.Equal("a", a.Slug);
        Assert.Equal("裝置離線要怎麼判斷？", a.Question);
        Assert.Equal(["一段時間沒收到心跳", "驅動程式發出的斷線事件"], a.Options.Select(o => o.Text));
        Assert.Equal([0, 1], a.Options.Select(o => o.Index));
        Assert.Equal([true, false], a.Options.Select(o => o.IsRecommended));
        Assert.Equal("建議", a.Options[0].RecommendText);
        Assert.Equal("其他", a.OtherLabel);
        Assert.Equal("理由：只有 USB 裝置會觸發驅動的斷線事件。", a.WhyText);
        Assert.Null(a.PickedText);
    }

    [Fact]
    [Trait("AC", "inbox.cards")]
    public void PickingAnOption_GoesToTheDraft_AndTheCardReadsPicked()
    {
        CardsHub();
        var page = Create();

        Card(page, "a").Options[1].IsSelected = true;

        Assert.Equal(new CardAnswer(1, null), Hub.State.Drafts[W4.Id].Answers["a"]);
        Assert.Equal("已選，待送出", Card(page, "a").PickedText);
        Assert.True(Card(page, "a").Options[1].IsSelected);
    }

    [Fact]
    [Trait("AC", "inbox.cards")]
    public void PickingOther_ShowsTheTextBox_AndTheTextGoesToTheDraft()
    {
        CardsHub();
        var page = Create();

        Card(page, "b").IsOtherSelected = true;
        Assert.True(Card(page, "b").IsOtherSelected);
        Card(page, "b").OtherText = "45 s";

        Assert.Equal(new CardAnswer(null, "45 s"), Hub.State.Drafts[W4.Id].Answers["b"]);
        Assert.Equal("45 s", Card(page, "b").OtherText);
    }

    [Fact]
    [Trait("AC", "inbox.cards")]
    public void EntriesMovedToDecisions_LeaveTheInbox()
    {
        CardsHub();
        var page = Create();

        _fixture.Read(W4, Req(CardB, CardC));

        Assert.Equal(["b"], Group(page, W4.Id).Cards.Select(c => c.Slug));
        Assert.Equal("1 題等你決定", Group(page, W4.Id).CountText);

        // b and the card that waited for it are both answered.
        _fixture.Read(W4, Req());

        Assert.Empty(Items<DecisionGroupViewModel>(page));
        Assert.DoesNotContain(page.Sections, s => s.Key == "decide");
    }

    [Fact]
    [Trait("AC", "inbox.card-answerable")]
    public void WithAnAppSession_TheCardsCanBeAnswered_AndSent()
    {
        CardsHub();

        var group = Group(Create(), W4.Id);

        Assert.True(group.IsAnswerable);
        Assert.Null(group.ReadOnlyText);
        Assert.Equal("送出回答（0）", group.SendLabel);
        Assert.All(group.Cards, c => Assert.False(c.IsReadOnly));
        Assert.Equal("其他", group.Cards[0].OtherLabel);
    }

    [Theory]
    [Trait("AC", "inbox.card-answerable")]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void AStoppedOrFailedAppSession_StillAnswers(bool stopped, int exitCode)
    {
        CardsHub();
        Hub.Apply(new AgentSessionEnded(S4, stopped, exitCode, stopped ? null : "boom", Now));

        Assert.True(Group(Create(), W4.Id).IsAnswerable);
    }

    [Fact]
    [Trait("AC", "inbox.card-answerable")]
    public void WithoutAnAppSession_TheCardsAreReadOnly()
    {
        ReadOnlyHub();

        var group = Group(Create(), W4.Id);
        var a = Assert.Single(group.Cards, c => c.Slug == "a");

        Assert.False(group.IsAnswerable);
        Assert.Equal("這個工作區的 agent 在終端機或 Claude Code Desktop 執行，請到那裡回答。", group.ReadOnlyText);
        Assert.Equal("開啟工作區資料夾", group.OpenFolderLabel);
        Assert.False(group.SendCommand.CanExecute(null));
        Assert.All(group.Cards, c => Assert.True(c.IsReadOnly));
        Assert.Equal("裝置離線要怎麼判斷？", a.Question);
        Assert.Equal(["一段時間沒收到心跳", "驅動程式發出的斷線事件"], a.Options.Select(o => o.Text));
        Assert.Equal([true, false], a.Options.Select(o => o.IsRecommended));
        Assert.Equal("理由：只有 USB 裝置會觸發驅動的斷線事件。", a.WhyText);
    }

    [Fact]
    [Trait("AC", "inbox.card-answerable")]
    public void ReadOnly_OpenFolder_OpensTheWorktreeInExplorer()
    {
        ReadOnlyHub();

        Group(Create(), W4.Id).OpenFolderCommand.Execute(null);

        Assert.Equal([W4.Path], _folders.Opened);
    }

    [Fact]
    [Trait("AC", "inbox.card-answerable")]
    public void AnAppSessionStarting_MakesTheCardsAnswerable_WithoutAPageChange()
    {
        ReadOnlyHub();
        var page = Create();
        Assert.False(Group(page, W4.Id).IsAnswerable);

        Hub.Apply(new AgentSessionOpened(S4, W4.Id, W4.Id + "-lead", Now));

        Assert.True(Group(page, W4.Id).IsAnswerable);
        Assert.Null(Group(page, W4.Id).ReadOnlyText);
        Assert.All(Group(page, W4.Id).Cards, c => Assert.False(c.IsReadOnly));
    }

    [Fact]
    [Trait("AC", "inbox.card-send")]
    public void NothingPicked_SendReadsZero_AndIsDisabled_TwoPicked_ReadsTwo()
    {
        CardsHub();
        var page = Create();

        Assert.Equal("送出回答（0）", Group(page, W4.Id).SendLabel);
        Assert.False(Group(page, W4.Id).SendCommand.CanExecute(null));

        AnswerAB(page);

        Assert.Equal("送出回答（2）", Group(page, W4.Id).SendLabel);
        Assert.True(Group(page, W4.Id).SendCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "inbox.card-send")]
    public async Task Send_GivesTheAppAgentOneMessage_WithEachQuestionAndAnswer()
    {
        CardsHub();
        var page = Create();
        AnswerAB(page);

        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        var (workspace, text) = Assert.Single(_conversations.Sent);
        Assert.Equal(W4.Id, workspace);
        Assert.Equal(
            Header + "\n- a（裝置離線要怎麼判斷？）：驅動程式發出的斷線事件\n- b（多久沒有心跳算離線？）：45 s",
            text);
    }

    [Fact]
    [Trait("AC", "inbox.card-send")]
    public async Task WhileTheSendRuns_TheButtonReadsSending_AndIsDisabled()
    {
        CardsHub();
        var page = Create();
        AnswerAB(page);
        _conversations.SendGate = new TaskCompletionSource<bool>();

        var sending = Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        Assert.Equal("送出中…", Group(page, W4.Id).SendLabel);
        Assert.False(Group(page, W4.Id).SendCommand.CanExecute(null));
        _conversations.SendGate.SetResult(true);
        await sending;
        Assert.Equal("送出回答（2）", Group(page, W4.Id).SendLabel);
    }

    [Fact]
    [Trait("AC", "inbox.card-send")]
    public async Task ASentAnswer_SaysSoWithShowConversation_AndThePageStays()
    {
        CardsHub();
        var page = Create();
        AnswerAB(page);

        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        var (message, label, action) = Assert.Single(_notifications.WithAction);
        Assert.Equal("已送出給 agent", message);
        Assert.Equal("看對話", label);
        Assert.Empty(_chat.Shown);
        action();
        Assert.Equal([(W4.Id, ChatFocus.End)], _chat.Shown);
    }

    [Fact]
    [Trait("AC", "inbox.card-send")]
    public async Task English_TheHeaderAndALine()
    {
        CardsHub();
        var page = Create(AppLocale.English);
        Card(page, "a").Options[1].IsSelected = true;

        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        Assert.Equal(
            "My answers to the Open questions of 20261209-device-refresh (write them in Decisions, by: developer):\n- a (裝置離線要怎麼判斷？): 驅動程式發出的斷線事件",
            Assert.Single(_conversations.Sent).Text);
    }

    [Fact]
    [Trait("AC", "inbox.card-sent")]
    public async Task AfterTheSend_SentAtTheTime_ThePicksStay_AndTheButtonWaitsForAChange()
    {
        CardsHub();
        TaipeiClock(new DateTimeOffset(2026, 12, 11, 14, 32, 0, TimeSpan.FromHours(8)));
        var page = Create();
        AnswerAB(page);

        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        var group = Group(page, W4.Id);
        Assert.Equal("已送出 14:32", group.SentText);
        Assert.Equal(["已送出", "已送出"], group.Cards.Select(c => c.StateText));
        Assert.True(Card(page, "a").Options[1].IsSelected);
        Assert.Equal("45 s", Card(page, "b").OtherText);
        Assert.Equal("送出回答（2）", group.SendLabel);
        Assert.False(group.SendCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "inbox.card-sent")]
    public async Task AChangedPick_ReadsPickedAgain_AndTheNextSendSendsEveryAnswer()
    {
        CardsHub();
        TaipeiClock(new DateTimeOffset(2026, 12, 11, 14, 32, 0, TimeSpan.FromHours(8)));
        var page = Create();
        AnswerAB(page);
        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        Card(page, "b").OtherText = "60 s";

        Assert.Equal("已送出", Card(page, "a").StateText);
        Assert.Equal("已選，待送出", Card(page, "b").StateText);
        Assert.True(Group(page, W4.Id).SendCommand.CanExecute(null));

        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        Assert.Equal(2, _conversations.Sent.Count);
        Assert.Equal(
            Header + "\n- a（裝置離線要怎麼判斷？）：驅動程式發出的斷線事件\n- b（多久沒有心跳算離線？）：60 s",
            _conversations.Sent[^1].Text);
    }

    [Fact]
    [Trait("AC", "inbox.card-sent")]
    public async Task ThePageAgain_StillReadsSent()
    {
        CardsHub();
        TaipeiClock(new DateTimeOffset(2026, 12, 11, 14, 32, 0, TimeSpan.FromHours(8)));
        var first = Create();
        AnswerAB(first);
        await Group(first, W4.Id).SendCommand.ExecuteAsync(null);

        var again = Create();

        Assert.Equal("已送出 14:32", Group(again, W4.Id).SentText);
        Assert.True(Card(again, "a").Options[1].IsSelected);
        Assert.False(Group(again, W4.Id).SendCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "inbox.card-sent")]
    public async Task OnAnotherDay_TheSentTimeHasItsDate()
    {
        CardsHub();
        TaipeiClock(new DateTimeOffset(2026, 12, 11, 14, 32, 0, TimeSpan.FromHours(8)));
        var page = Create();
        AnswerAB(page);
        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        _time.Advance(TimeSpan.FromDays(1));
        _fixture.List(W4);

        Assert.Equal("已送出 12/11 14:32", Group(page, W4.Id).SentText);
    }

    [Fact]
    [Trait("AC", "inbox.card-send-failed")]
    public async Task AFailedSend_SaysWhyInTheGroupAndTheSnackbar_AndThePicksStay()
    {
        CardsHub();
        Hub.Apply(new AgentSessionEnded(S4, false, 1, "starting claude\nboom", Now));
        var page = Create();
        AnswerAB(page);
        _conversations.Result = false;

        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        var group = Group(page, W4.Id);
        Assert.Equal("無法送出：boom", group.SendErrorText);
        Assert.Equal(["無法送出：boom"], _notifications.Shown);
        Assert.Empty(_notifications.WithAction);
        Assert.Null(group.SentText);
        Assert.True(Card(page, "a").Options[1].IsSelected);
        Assert.Equal("45 s", Card(page, "b").OtherText);
        Assert.True(group.SendCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "inbox.card-send-failed")]
    public async Task AFailedSendWithoutAFailedSession_SaysTheAgentDidNotGetIt()
    {
        CardsHub();
        var page = Create();
        AnswerAB(page);
        _conversations.Result = false;

        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        Assert.Equal("無法送出：agent 沒有收到訊息", Group(page, W4.Id).SendErrorText);
    }

    [Fact]
    [Trait("AC", "inbox.card-send-failed")]
    public async Task TheNextSendThatWorks_ClearsTheError()
    {
        CardsHub();
        var page = Create();
        AnswerAB(page);
        _conversations.Result = false;
        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        _conversations.Result = true;
        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        Assert.Null(Group(page, W4.Id).SendErrorText);
        Assert.NotNull(Group(page, W4.Id).SentText);
    }

    // send-beside-terminal: the app's session stopped and the list says w4 runs, so a terminal's agent is at work.
    private void BesideATerminalHub()
    {
        CardsHub();
        Hub.Apply(new AgentSessionEnded(S4, true, 0, null, Now));
        _fixture.List(W4 with { Activity = AgentActivity.Running, ActivityUpdatedAt = Now.AddMinutes(1) });
    }

    [Fact]
    [Trait("AC", "inbox.card-send-confirm")]
    public async Task BesideATerminalsAgent_SendAsksFirst()
    {
        BesideATerminalHub();
        var page = Create();
        Card(page, "a").Options[1].IsSelected = true;

        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        var group = Group(page, W4.Id);
        Assert.Empty(_conversations.Sent);
        Assert.True(group.IsConfirming);
        Assert.Equal("終端機裡已有 agent 在這個工作區工作，仍要再啟動一個？", group.ConfirmText);
        Assert.Equal("仍要送出", group.ConfirmSendLabel);
        Assert.Equal("取消", group.ConfirmCancelLabel);
    }

    [Fact]
    [Trait("AC", "inbox.card-send-confirm")]
    public async Task Cancel_SendsNothing()
    {
        BesideATerminalHub();
        var page = Create();
        Card(page, "a").Options[1].IsSelected = true;
        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        Group(page, W4.Id).CancelConfirmCommand.Execute(null);

        Assert.False(Group(page, W4.Id).IsConfirming);
        Assert.Empty(_conversations.Sent);
    }

    [Fact]
    [Trait("AC", "inbox.card-send-confirm")]
    public async Task SendAnyway_SendsOnce()
    {
        BesideATerminalHub();
        var page = Create();
        Card(page, "a").Options[1].IsSelected = true;
        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        await Group(page, W4.Id).ConfirmSendCommand.ExecuteAsync(null);

        Assert.False(Group(page, W4.Id).IsConfirming);
        Assert.Single(_conversations.Sent);
    }

    [Fact]
    [Trait("AC", "inbox.card-send-confirm")]
    public async Task NoTerminalAgent_SendsAtOnce()
    {
        CardsHub();
        var page = Create();
        Card(page, "a").Options[1].IsSelected = true;

        await Group(page, W4.Id).SendCommand.ExecuteAsync(null);

        Assert.False(Group(page, W4.Id).IsConfirming);
        Assert.Single(_conversations.Sent);
    }

    // w5 in verify (m1 no result, m2 PASS at HEAD, auto x no result), w8 in implement with a manual case not ok,
    // w9 in pr with a manual case verified at an older commit.
    private static readonly WorkspaceInfo W8 = Ws("20261211-w8", "implement", AgentActivity.Idle, null);
    private static readonly WorkspaceInfo W9 = Ws("20261211-w9", "pr", AgentActivity.Idle, null);

    private void VerifyHub()
    {
        _fixture.OpenRepository();
        _fixture.List(W5, W8, W9);
        _fixture.Read(W5, verify: Verify(Manual("m1", ok: false), Manual("m2", ok: true), new CaseVerification("x", "auto", null, false, false, "not verified")));
        _fixture.Read(W8, verify: Verify(Manual("m8", ok: false)));
        _fixture.Read(W9, verify: Verify(new CaseVerification("m9", "manual", new LatestResult("PASS", "old", "developer", null, null, Now), false, false, "outdated")));
    }

    [Fact]
    [Trait("AC", "inbox.verify-item")]
    public void VerifyItems_ForVerifyAndPr_WithTheManualCases()
    {
        VerifyHub();

        var page = Create();

        var items = Section(page, "verify").Items.Cast<VerifyItemViewModel>().ToList();
        Assert.Equal([W5.Id, W9.Id], items.Select(i => i.WorkspaceId));
        Assert.Equal("還有 1 個 case 要你手動檢查：m1", items[0].Text);
        Assert.Equal(["m1"], items[0].CaseIds);
        Assert.Equal(["m9"], items[1].CaseIds);
    }

    [Fact]
    [Trait("AC", "inbox.verify-item")]
    public void ManualCaseRecordedAtHead_TheItemIsGone()
    {
        VerifyHub();
        var page = Create();

        _fixture.Read(W5, verify: Verify(Manual("m1", ok: true), Manual("m2", ok: true), new CaseVerification("x", "auto", null, false, false, "not verified")));

        Assert.Equal([W9.Id], Section(page, "verify").Items.Select(i => i.WorkspaceId));
    }

    private void CloseHub()
    {
        _fixture.OpenRepository();
        _fixture.List(W6);
        _fixture.Read(W6);
        Hub.Apply(new MergesChecked([W6.Id], Now));
    }

    [Fact]
    [Trait("AC", "inbox.close-item")]
    public void CloseItem_ReadsMergedIntoTheBase()
    {
        CloseHub();

        var close = Assert.Single(Items<CloseItemViewModel>(Create()));

        Assert.Equal(W6.Id, close.WorkspaceId);
        Assert.Equal("已合併 可以收尾", close.TitleText);
        Assert.Equal("分支已合併進 develop。收尾會執行 sforge close。", close.Text);
        Assert.Equal("收尾", close.CloseLabel);
        Assert.False(close.IsConfirming);
    }

    [Fact]
    [Trait("AC", "inbox.close-item")]
    public void Close_AsksOnce_CancelRunsNothing()
    {
        CloseHub();
        var close = Assert.Single(Items<CloseItemViewModel>(Create()));

        close.CloseCommand.Execute(null);

        Assert.True(close.IsConfirming);
        Assert.Equal("收尾會刪除這個工作區的 worktree 和本機分支（分支已合併，程式碼不會遺失）。", close.ConfirmText);
        Assert.Equal("取消", close.CancelLabel);
        Assert.Equal("確定收尾", close.ConfirmLabel);

        close.CancelCommand.Execute(null);

        Assert.False(close.IsConfirming);
        Assert.Empty(_closer.Closed);
    }

    [Fact]
    [Trait("AC", "inbox.close-item")]
    public async Task Confirm_ClosesTheWorkspace_AndSaysSo()
    {
        CloseHub();
        var close = Assert.Single(Items<CloseItemViewModel>(Create()));
        close.CloseCommand.Execute(null);

        await close.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal([W6.Id], _closer.Closed);
        Assert.Equal(["已收尾 " + W6.Title], _notifications.Shown);
    }

    [Fact]
    [Trait("AC", "inbox.close-item")]
    public async Task CloseThatFails_StaysAndShowsTheMessage()
    {
        CloseHub();
        var page = Create();
        _closer.Result = "feat/w6 has commits that are not in develop.";
        var close = Assert.Single(Items<CloseItemViewModel>(page));
        close.CloseCommand.Execute(null);

        await close.ConfirmCommand.ExecuteAsync(null);

        var stays = Assert.Single(Items<CloseItemViewModel>(page));
        Assert.Equal("無法收尾：feat/w6 has commits that are not in develop.", stays.ErrorText);
        Assert.Empty(_notifications.Shown);
    }

    [Fact]
    [Trait("AC", "inbox.page-states")]
    public void OpenButNotEveryWorkspaceRead_ShowsLoading_AndNoSection()
    {
        var page = Create();
        _fixture.OpenRepository();
        _fixture.List(W3, W4);
        _fixture.Read(W3);

        Assert.True(page.IsLoading);
        Assert.Equal("正在讀取…", page.LoadingText);
        Assert.Empty(page.Sections);
        Assert.False(page.IsEmpty);
    }

    [Fact]
    [Trait("AC", "inbox.page-states")]
    public void EveryWorkspaceRead_ShowsTheSections()
    {
        var page = Create();
        _fixture.OpenRepository();
        _fixture.List(W3, W4);
        _fixture.Read(W3);

        _fixture.Read(W4, Req(CardA));

        Assert.False(page.IsLoading);
        Assert.Equal(["stops", "decide"], page.Sections.Select(s => s.Key));
    }

    [Fact]
    [Trait("AC", "inbox.page-states")]
    public void AFailedRead_CountsAsRead_AndNothingLeftShowsTheEmptyText()
    {
        var idle = Ws("20261211-idle", "implement", AgentActivity.Idle, null);
        var page = Create();
        _fixture.OpenRepository();
        _fixture.List(idle);

        Hub.Apply(new DetailsFailed(idle.Id, "boom", Now));

        Assert.False(page.IsLoading);
        Assert.True(page.IsEmpty);
        Assert.Empty(page.Sections);
    }

    [Fact]
    [Trait("AC", "inbox.page-states")]
    public void TitleAndLead()
    {
        var page = Create();

        Assert.Equal("收件匣", page.Title);
        Assert.Equal("要你處理的事，最急的在最上面。處理完就會消失。", page.Lead);
    }
}
