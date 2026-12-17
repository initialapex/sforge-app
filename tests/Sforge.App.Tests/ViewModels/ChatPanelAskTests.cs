using System.Text.Json;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// An AskUserQuestion prompt in the conversation (ask-no-permission, ask-mockup): a question card instead of the
/// permission card, the answer's summary after it, and the page's 送出回答 answering the prompt.
/// </summary>
public sealed class ChatPanelAskTests : IDisposable
{
    internal const string Color = "你最喜歡哪個顏色？";
    internal const string Fruit = "你喜歡哪些水果？";

    internal const string TwoQuestions = """
        {"questions":[
          {"question":"你最喜歡哪個顏色？","header":"顏色","options":[{"label":"紅色","description":"熱情"},{"label":"藍色","description":"冷靜"}],"multiSelect":false},
          {"question":"你喜歡哪些水果？","header":"水果","options":[{"label":"蘋果"},{"label":"香蕉"},{"label":"芒果","description":"夏天"}],"multiSelect":true}
        ]}
        """;

    private readonly ChatHarness _h = new();

    public ChatPanelAskTests()
    {
        _h.Open(SA, A);
        _h.Say(SA, "go");
        _h.Panel.Show(A);
    }

    public void Dispose() => _h.Dispose();

    /// <summary>An AskUserQuestion request of <paramref name="session"/>.</summary>
    internal static PermissionAsked Question(Guid session, string requestId, string input = TwoQuestions) =>
        new(session, requestId, "AskUserQuestion", "tool-" + requestId, JsonDocument.Parse(input).RootElement.Clone(), PermissionRisk.Normal, [], null);

    internal static Dictionary<string, string> BothAnswers() => new() { [Color] = "藍色", [Fruit] = "蘋果, 芒果, 榴槤" };

    // The tool line claude reports, then the prompt for it.
    private EntryView Ask()
    {
        _h.Chat(new ToolCalled(SA, "tool-q", "AskUserQuestion", JsonDocument.Parse(TwoQuestions).RootElement.Clone()));
        _h.Hub.Apply(new PermissionRequested(Question(SA, "q"), Now));
        return _h.Entries[^1];
    }

    [Fact]
    [Trait("AC", "ask.transcript")]
    public void TheWaitingPrompt_IsAQuestionCard_NotAPermissionCard()
    {
        var entry = Ask();

        Assert.Equal((EntryKind.Ask, null as PermissionView), (entry.Kind, entry.Permission));
        var card = entry.Ask!;
        Assert.Equal(("q", "agent 問你 2 個問題"), (card.RequestId, card.Title));
        Assert.Equal(
            [("顏色", Color, false), ("水果", Fruit, true)],
            card.Questions.Select(q => (q.Header, q.Question, q.MultiSelect)));
        Assert.Equal([new AskOptionView("紅色", "熱情"), new AskOptionView("藍色", "冷靜")], card.Questions[0].Options);
        Assert.Equal(["蘋果", "香蕉", "芒果"], card.Questions[1].Options.Select(o => o.Label));
        Assert.All(card.Questions, q => Assert.Null(q.Answer));
    }

    [Fact]
    [Trait("AC", "ask.transcript")]
    public void WhileItWaits_TheHeadSaysItWaitsForAnswers()
    {
        Ask();

        Assert.Equal(("waiting", "等你回答"), (_h.Header.StateKey, _h.Header.StateText));
    }

    [Fact]
    [Trait("AC", "ask.transcript")]
    public void Answered_TheCardBecomesTheSummary_AndTheToolLineSaysAnswered()
    {
        var id = Ask().Id;

        _h.Hub.Apply(new PermissionResolved("q", Now) { Answer = PermissionAnswer.Answered(BothAnswers()) });
        _h.Chat(new ToolResult(SA, "tool-q", "Your questions have been answered: ...", false));

        var summary = _h.Entries.Single(e => e.Id == id);
        Assert.Equal((EntryKind.Answered, "ask-answered-q", "你回答了"), (summary.Kind, summary.DataId, summary.Ask!.Title));
        Assert.Equal([("顏色", "藍色"), ("水果", "蘋果, 芒果, 榴槤")], summary.Ask.Questions.Select(q => (q.Header, q.Answer)));
        var tool = _h.Entries.Single(e => e.Kind == EntryKind.Tool);
        Assert.Equal("已回答", tool.Result);
    }

    [Fact]
    [Trait("AC", "ask.transcript")]
    public void Withdrawn_TheCardBecomesTheCancelledLine_AndTheToolLineSaysCancelled()
    {
        var id = Ask().Id;

        _h.Hub.Apply(new PermissionResolved("q", Now));
        _h.Chat(new ToolResult(SA, "tool-q", "The user doesn't want to proceed with this tool use.", true));

        var line = _h.Entries.Single(e => e.Id == id);
        Assert.Equal((EntryKind.Line, "ask-withdrawn-q"), (line.Kind, line.DataId));
        Assert.StartsWith("這些問題已取消", line.Text, StringComparison.Ordinal);
        Assert.Equal("已取消", _h.Entries.Single(e => e.Kind == EntryKind.Tool).Result);
    }

    // ask-fallback and other-cards-unchanged: what is not a readable question keeps the permission card.
    [Theory]
    [Trait("AC", "ask.transcript")]
    [InlineData("AskUserQuestion", """{"questions":[]}""")]
    [InlineData("Bash", """{"command":"git push"}""")]
    public void WithoutReadableQuestions_ThePermissionCardStays(string tool, string input)
    {
        _h.Hub.Apply(new PermissionRequested(
            new PermissionAsked(SA, "p", tool, "tool-p", JsonDocument.Parse(input).RootElement.Clone(), PermissionRisk.Normal, [], null), Now));

        var entry = _h.Entries[^1];
        Assert.Equal((EntryKind.Permission, null as AskView), (entry.Kind, entry.Ask));
    }

    [Fact]
    [Trait("AC", "ask.chat-answer")]
    public void SendFromThePage_AnswersThePromptWithEveryQuestionsAnswer()
    {
        Ask();

        _h.Page.Receive(new AskAnswerMessage("q", [new AskPick(["藍色"]), new AskPick(["蘋果", "芒果"], "榴槤")]));

        var (requestId, answer) = Assert.Single(_h.Sessions.Answers);
        Assert.Equal(("q", true), (requestId, answer.Allow));
        Assert.Equal(BothAnswers(), answer.Answers);
    }

    // A send that misses a question is not an answer: the card stays and nothing reaches the agent.
    [Fact]
    [Trait("AC", "ask.chat-answer")]
    public void ASendWithAnUnansweredQuestion_AnswersNothing()
    {
        Ask();

        _h.Page.Receive(new AskAnswerMessage("q", [new AskPick(["藍色"]), new AskPick([], "  ")]));

        Assert.Empty(_h.Sessions.Answers);
    }
}
