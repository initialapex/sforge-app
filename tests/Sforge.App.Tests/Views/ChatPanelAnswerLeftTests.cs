using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.Views;

/// <summary>The chat shows one line for the question that the card on the left asks (chat-one-question).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class ChatPanelAnswerLeftTests
{
    private static void Run(Action<OneCardBench> test) => OneCardBench.Run(() => new OneCardBench(), null, b =>
    {
        b.Panel.Show("w1");
        b.Ask("q", Scope, Notice);
        test(b);
    });

    [Fact]
    [Trait("AC", "chat-panel.answer-left")]
    public void TheQuestionOfTheCard_IsOneLineInTheChat() => Run(b =>
        Assert.Equal("在左邊回答", b.ChatEntry("q").Ask!.LeftText));

    [Fact]
    [Trait("AC", "chat-panel.answer-left")]
    public void OnceSentOnTheLeft_TheLineIsTheSummaryOfTheAnswers() => Run(b =>
    {
        Assert.NotNull(b.ChatEntry("q").Ask!.LeftText);
        b.Click("DetailQuestionOption-q-0-1");
        b.Click("DetailQuestionOption-q-1-0");
        b.Click("DetailQuestionSend-q");

        var ask = b.ChatEntry("q").Ask!;
        Assert.Null(ask.LeftText);
        Assert.Equal(["更新整份清單", "訊息列"], ask.Questions.Select(q => q.Answer));
    });

    [Fact]
    [Trait("AC", "chat-panel.answer-left")]
    public void AQuestionThatIsNotOnTheLeftYet_KeepsItsCard() => Run(b =>
    {
        b.Ask("later", Limit);

        Assert.NotNull(b.ChatEntry("q").Ask!.LeftText);
        Assert.Null(b.ChatEntry("later").Ask!.LeftText);

        b.Withdraw("q");
        Assert.NotNull(b.ChatEntry("later").Ask!.LeftText);
    });

    [Fact]
    [Trait("AC", "chat-panel.answer-left")]
    public void AChatWithoutAWorkspace_KeepsItsCard() => Run(b =>
    {
        Assert.NotNull(b.ChatEntry("q").Ask!.LeftText);
        var chat = Guid.NewGuid();
        b.Hub.Apply(new AgentSessionOpened(chat, null, "chat", b.Time) { IsChat = true });
        b.Hub.Apply(new MessageSent(chat, "hi", b.Time));
        b.Panel.ShowSession(chat);

        b.Ask(AskOf("free", Limit) with { SessionId = chat });

        Assert.Null(b.ChatEntry("free").Ask!.LeftText);
    });
}
