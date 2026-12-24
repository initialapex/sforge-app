using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What the conversation shows of a withdrawn question whose answers were begun, and of a recommendation it cannot mark.</summary>
public sealed class CancelledQuestionEntryTests : IDisposable
{
    private readonly DecisionBench _b = new();

    [Fact]
    public void AWithdrawnQuestion_KeepsItsAnswers_UntilTheyAreClosed()
    {
        _b.Ask("q", Limit, Notice);
        _b.Card.Cards[0].Options[1].IsSelected = true;

        _b.Withdraw("q");

        var kept = _b.PanelEntry("q");
        Assert.Equal(EntryKind.Line, kept.Kind);
        Assert.Equal("ask-withdrawn-q", kept.DataId);
        Assert.Equal("這些問題已取消，你的回答沒有送出。", kept.Ask!.Title);
        Assert.Equal(["30 秒", null], kept.Ask.Questions.Select(q => q.Answer));

        _b.Hub.Apply(new CancelledQuestionsDismissed("q", _b.H.Time.GetUtcNow()));

        var closed = LastWithdrawn();
        Assert.Equal(kept with { Ask = null }, closed);
    }

    [Fact]
    public void AWithdrawnQuestionWithoutAnswers_IsALine()
    {
        _b.Ask("q", Limit);
        _b.Withdraw("q");

        Assert.Null(LastWithdrawn().Ask);
    }

    [Fact]
    public void SeveralRecommendations_SayWhyNoneIsMarked()
    {
        _b.Ask("q", new AskedQuestion("逾時", "等多久？", new("10 秒", "優點：快。缺點：會誤判。建議：快。"), new("30 秒", "優點：穩。缺點：慢。建議：穩。")), Notice);

        var questions = _b.PanelEntry("q").Ask!.Questions;
        Assert.Equal("不只一個選項標了建議，所以沒有標在選項上。", questions[0].Content!.RecommendNote);
        Assert.NotNull(questions[0].Content!.RecommendText);
        Assert.Null(questions[1].Content!.RecommendNote);
        Assert.Equal(questions[0].Content!.RecommendNote, _b.Card.Cards[0].RecommendNote);
        Assert.Null(_b.Card.Cards[1].RecommendNote);
    }

    private EntryView LastWithdrawn() => _b.Web.Posted.OfType<EntryMessage>().Last(m => m.Entry.DataId == "ask-withdrawn-q").Entry;

    public void Dispose() => _b.Dispose();
}
