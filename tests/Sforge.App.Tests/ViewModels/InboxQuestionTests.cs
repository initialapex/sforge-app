using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.InboxHub;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// An AskUserQuestion prompt in the inbox (ask-where, ask-answering, ask-mockup): a question item instead of a
/// permission item, 送出回答 once every question has an answer, and one answer that settles the prompt everywhere.
/// </summary>
public sealed class InboxQuestionTests
{
    private readonly FakeTimeProvider _time = new(Now);
    private readonly InboxHub _fixture = new();
    private readonly FakeAgentSessions _sessions = new();

    private ForgeHub Hub => _fixture.Hub;

    private InboxViewModel Create() =>
        new(Hub, _sessions, new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(),
            new Localizer(AppLocale.TraditionalChinese), _time, new FakeChatPanel(), new FakeConversations());

    // w1 with the app's session S1, which asks two questions.
    private void Asks()
    {
        _fixture.OpenRepository();
        _fixture.List(W1);
        _fixture.Read(W1);
        Hub.Apply(new AgentSessionOpened(S1, W1.Id, W1.Id + "-lead", Now.AddMinutes(-10)));
        Hub.Apply(new PermissionRequested(ChatPanelAskTests.Question(S1, "q"), Now.AddMinutes(-1)));
    }

    private static QuestionItemViewModel Item(InboxViewModel page) =>
        Assert.Single(page.Sections.SelectMany(s => s.Items).OfType<QuestionItemViewModel>());

    [Fact]
    [Trait("AC", "ask.inbox")]
    public void TheInbox_ShowsAQuestionItem_NotAPermissionItem()
    {
        Asks();
        var page = Create();

        Assert.Empty(page.Sections.SelectMany(s => s.Items).OfType<PermissionItemViewModel>());
        var item = Item(page);
        Assert.Equal(("q", "agent 問你 2 個問題", W1.Id), (item.RequestId, item.KindText, item.WorkspaceId));
        Assert.Equal(
            [("顏色", ChatPanelAskTests.Color, false), ("水果", ChatPanelAskTests.Fruit, true)],
            item.Cards.Select(c => (c.Header, c.Question, c.MultiSelect)));
        Assert.Equal([("紅色", "熱情"), ("藍色", "冷靜")], item.Cards[0].Options.Select(o => (o.Label, o.Description)));
        Assert.Equal(["InboxQuestionOption-q-1-0", "InboxQuestionOption-q-1-1", "InboxQuestionOption-q-1-2"], item.Cards[1].Options.Select(o => o.AutomationId));
    }

    [Fact]
    [Trait("AC", "ask.inbox")]
    public void Send_WaitsUntilEveryQuestionHasAnAnswer()
    {
        Asks();
        var item = Item(Create());

        Assert.False(item.SendCommand.CanExecute(null));
        Assert.Equal("還有 2 題沒回答", item.MissingText);

        item.Cards[0].Options[1].IsSelected = true;
        Assert.Equal("還有 1 題沒回答", item.MissingText);

        // 其他 without text is no answer.
        item.Cards[1].IsOtherSelected = true;
        Assert.Equal("還有 1 題沒回答", item.MissingText);
        Assert.False(item.SendCommand.CanExecute(null));

        item.Cards[1].OtherText = "榴槤";
        Assert.Null(item.MissingText);
        Assert.True(item.SendCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "ask.inbox")]
    public void Send_AnswersThePrompt_AndTheItemLeaves()
    {
        Asks();
        var page = Create();
        var item = Item(page);

        item.Cards[0].Options[1].IsSelected = true;
        item.Cards[1].Options[0].IsSelected = true;
        item.Cards[1].Options[2].IsSelected = true;
        item.Cards[1].IsOtherSelected = true;
        item.Cards[1].OtherText = "榴槤";
        item.SendCommand.Execute(null);

        var (requestId, answer) = Assert.Single(_sessions.Answers);
        Assert.Equal(("q", true), (requestId, answer.Allow));
        Assert.Equal(ChatPanelAskTests.BothAnswers(), answer.Answers);

        // The fake answers through the hub, as AgentSessions does: the prompt is resolved everywhere.
        Hub.Apply(new PermissionResolved("q", Now) { Answer = answer });
        Assert.Empty(page.Sections.SelectMany(s => s.Items).OfType<QuestionItemViewModel>());
    }

    // A single-select question keeps one pick.
    [Fact]
    [Trait("AC", "ask.inbox")]
    public void ASingleSelectQuestion_KeepsOnePick()
    {
        Asks();
        var card = Item(Create()).Cards[0];

        card.Options[0].IsSelected = true;
        card.Options[1].IsSelected = true;

        Assert.Equal([false, true], card.Options.Select(o => o.IsSelected));
    }
}

/// <summary>What waits for the developer names a question as a question, not as a permission (ask-mockup).</summary>
public sealed class QuestionWaitingTextsTests
{
    private static readonly Guid S = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");

    [Fact]
    [Trait("AC", "ask.inbox")]
    public void TheNowCard_SaysTheAgentWaitsForAnswers_WithTheHeaders()
    {
        var h = new DetailHarness();
        h.List(DetailHarness.Ws("w1", "implement", AgentActivity.Waiting, DetailHarness.Now));
        h.Read("w1", DetailHarness.Req(open: []), DetailHarness.Verify());
        var page = new WorkspaceDetailViewModel(
            h.Hub, h.Details, h.Navigation, h.Folders, h.Terminal, new Localizer(AppLocale.TraditionalChinese), h.Time, new FakeChatPanel());
        page.Open("w1");
        h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", DetailHarness.Now));
        h.Hub.Apply(new MessageSent(S, "go", DetailHarness.Now));

        h.Hub.Apply(new PermissionRequested(ChatPanelAskTests.Question(S, "q"), DetailHarness.Now));

        Assert.Equal("agent 等你回答 2 個問題：顏色、水果", page.Banner!.Text);
        Assert.Equal(BannerState.Waiting, page.Banner.State);
        Assert.Equal("到對話處理", page.Banner.ActionText);
    }

    [Fact]
    [Trait("AC", "ask.inbox")]
    public void MoreThanThreeHeaders_EndWithEtc()
    {
        const string four = """
            {"questions":[
              {"question":"q1","header":"一","options":[{"label":"a"},{"label":"b"}]},
              {"question":"q2","header":"二","options":[{"label":"a"},{"label":"b"}]},
              {"question":"q3","header":"三","options":[{"label":"a"},{"label":"b"}]},
              {"question":"q4","header":"四","options":[{"label":"a"},{"label":"b"}]}
            ]}
            """;
        var h = new DetailHarness();
        h.List(DetailHarness.Ws("w1", "implement", AgentActivity.Waiting, DetailHarness.Now));
        h.Read("w1", DetailHarness.Req(open: []), DetailHarness.Verify());
        var page = new WorkspaceDetailViewModel(
            h.Hub, h.Details, h.Navigation, h.Folders, h.Terminal, new Localizer(AppLocale.TraditionalChinese), h.Time, new FakeChatPanel());
        page.Open("w1");
        h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", DetailHarness.Now));

        h.Hub.Apply(new PermissionRequested(ChatPanelAskTests.Question(S, "q", four), DetailHarness.Now));

        Assert.Equal("agent 等你回答 4 個問題：一、二、三等", page.Banner!.Text);
    }
}

/// <summary>The 對話 page's row of a chat whose agent asks: 等你回答, where a permission reads 等你允許 (ask-mockup).</summary>
public sealed class ChatRowQuestionTests : IDisposable
{
    private static readonly Guid C1 = Guid.Parse("c1000000-0000-0000-0000-000000000001");

    private readonly ChatHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "ask.inbox")]
    public void AChatThatAsks_ReadsWaitingForAnswers()
    {
        _h.Hub.Apply(new AgentSessionOpened(C1, null, "chat-c1", ChatHarness.Now) { IsChat = true, WorkingDirectory = ChatHarness.Repo });
        _h.Hub.Apply(new MessageSent(C1, "Fix login", ChatHarness.Now));
        var page = new ChatsViewModel(_h.Hub, _h.Conversations, _h.Sessions, new FakeClaudeTranscripts(), new Localizer(AppLocale.TraditionalChinese), _h.Time);

        _h.Hub.Apply(new PermissionRequested(ChatPanelAskTests.Question(C1, "q"), ChatHarness.Now));

        var row = Assert.Single(page.Rows, r => r.AutomationId == "ChatRow-" + C1.ToString("D"));
        Assert.Equal((true, "waiting", "等你回答"), (row.IsWaiting, row.StateKey, row.StateText));
    }
}
