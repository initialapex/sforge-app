using System.Windows.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Views;

/// <summary>What waits for the developer is one card in the place of the banner (one-place-card, card-other-tabs, card-never-replaced).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class WaitCardTests
{
    private const string Card = "DetailWaitCard";
    private const string Line = "DetailWaitLineButton";
    private const string More = "DetailWaitCardMoreText";
    private const string Receipt = "DetailQuestionAnswered-q";
    private const string FirstB = "DetailQuestionOption-q-0-1";
    private const string SecondA = "DetailQuestionOption-q-1-0";

    private static void Run(Action<OneCardBench> test, Action<OneCardBench>? before = null, string phase = "implement") =>
        OneCardBench.Run(() => new OneCardBench(phase), before, test);

    // ---------- wait-card.in-place ----------

    [Fact]
    [Trait("AC", "wait-card.in-place")]
    public void BothQuestions_AreOnOneCard_InThePlaceOfTheBanner() => Run(b =>
    {
        var banner = b.Top("DetailBanner");

        b.Ask("q", Scope, Notice);

        Assert.True(b.IsInCard("DetailQuestionCard-q-0"));
        Assert.True(b.IsInCard("DetailQuestionCard-q-1"));
        Assert.Equal(banner, b.Top(Card), 1.0);
        Assert.False(b.Shows("DetailBanner"));
        Assert.False(b.Shows("DetailBannerAction"));
    });

    [Fact]
    [Trait("AC", "wait-card.in-place")]
    public void OneAnswerOfTwo_CannotBeSent_AndTheOtherQuestionIsNamed() => Run(b =>
    {
        b.Ask("q", Scope, Notice);

        b.Click(FirstB);

        Assert.True(b.IsInCard("DetailQuestionSend-q"));
        Assert.False(b["DetailQuestionSend-q"].IsEnabled);
        Assert.Contains("通知方式", b.Text("DetailQuestionMissing-q"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "wait-card.in-place")]
    public void BothAnswers_ReachTheAgent_AndTheReceiptTakesThePlaceOfTheCard() => Run(b =>
    {
        b.Ask("q", Scope, Notice);
        Assert.True(b.Shows(Card));
        b.Click(FirstB);
        b.Click(SecondA);

        b.Click("DetailQuestionSend-q");

        var (requestId, answer) = Assert.Single(b.Agents.Answers);
        Assert.Equal("q", requestId);
        Assert.Equal(new Dictionary<string, string> { ["要更新哪些列？"] = "更新整份清單", ["怎麼通知？"] = "訊息列" }, answer.Answers);
        Assert.False(b.Shows(Card));
        Assert.True(b.Shows(Receipt));
    });

    // ---------- wait-card.permission ----------

    [Theory]
    [Trait("AC", "wait-card.permission")]
    [InlineData(PermissionRisk.Normal, true, false)]
    [InlineData(PermissionRisk.Risky, false, true)]
    public void APermission_IsTheCard_WithItsDefaultAction(PermissionRisk risk, bool allowIsDefault, bool denyIsDefault) => Run(b =>
    {
        b.AskCommand("p", risk);

        Assert.True(b.IsInCard("DetailPermission-p"));
        Assert.False(b.Shows("DetailBanner"));
        Assert.Equal("允許一次", b.Text("DetailPermissionAllow-p").Replace("仍要", string.Empty, StringComparison.Ordinal));
        Assert.Equal("拒絕…", b.Text("DetailPermissionDeny-p"));
        var prompt = Assert.IsType<PermissionItemViewModel>(b["DetailPermission-p"].DataContext);
        Assert.Equal((allowIsDefault, denyIsDefault), (prompt.IsAllowDefault, prompt.IsDenyDefault));
        if (denyIsDefault)
        {
            Assert.False(b.Shows("DetailPermissionAllowSession-p"));
        }
    });

    // ---------- wait-card.no-replace ----------

    [Fact]
    [Trait("AC", "wait-card.no-replace")]
    public void WhatComesLater_IsOnlyCounted_UntilTheCardIsSent() => Run(b =>
    {
        b.Ask("q", Scope, Notice);
        b.Click(FirstB);
        Assert.False(b.Shows(More));

        b.AskCommand("p");
        Assert.True(b.IsInCard("DetailQuestion-q"));
        Assert.True(b.IsPicked(FirstB));
        Assert.Equal("另有 1 件", b.Text(More));

        b.StopAt(StopHarness.SpecFinal());
        Assert.True(b.IsInCard("DetailQuestion-q"));
        Assert.True(b.IsPicked(FirstB));
        Assert.Equal("另有 2 件", b.Text(More));

        b.Click(SecondA);
        b.Click("DetailQuestionSend-q");
        Assert.True(b.IsInCard("DetailPermission-p"));
        Assert.False(b.Shows("DetailQuestion-q"));
    });

    // ---------- wait-card.other-tab ----------

    [Fact]
    [Trait("AC", "wait-card.other-tab")]
    public void OnAnotherTab_TheCardIsOneLine_ThatOpensInPlace() => Run(b =>
    {
        b.Select(DetailTab.Spec);
        b.Ask("q", Scope, Notice);
        Assert.True(b.Shows(Line));
        Assert.False(b.Shows(Card));

        b.Click(Line);

        Assert.True(b.Shows(Card));
        Assert.Equal(DetailTab.Spec, b.Page.SelectedTab);
        Assert.Equal("DetailQuestionOption-q-0-0", ViewHost.Focused);
    });

    [Fact]
    [Trait("AC", "wait-card.other-tab")]
    public void Esc_FoldsTheCard_AndTheAnswerStays() => Run(b =>
    {
        b.Select(DetailTab.Spec);
        b.Ask("q", Scope, Notice);
        b.Click(Line);
        b.Click(FirstB);
        b[FirstB].Focus();

        ViewHost.Press(Key.Escape);

        Assert.False(b.Shows(Card));
        Assert.Equal(Line, ViewHost.Focused);
        b.Click(Line);
        Assert.True(b.IsPicked(FirstB));
        Assert.Equal(FirstB, ViewHost.Focused);
    });

    [Fact]
    [Trait("AC", "wait-card.other-tab")]
    public void AFoldedCardThatCounts_SaysWhatItSends_CanBeUndone_AndIsSentInTime() => Run(b =>
    {
        b.Select(DetailTab.Spec);
        b.Ask("q", Scope);
        b.Click(Line);
        b.Click(FirstB);
        b.Click("DetailWaitCardCollapseButton");

        Assert.False(b.Shows(Card));
        Assert.Contains("5 秒後送出：更新整份清單", b.Text(Line), StringComparison.Ordinal);

        b.Click("DetailBannerUndo");
        Assert.DoesNotContain("秒後送出", b.Text(Line), StringComparison.Ordinal);
        b.Pass(10);
        Assert.Empty(b.Agents.Answers);

        b.Click(Line);
        b.Click(FirstB);
        b.Click("DetailWaitCardCollapseButton");
        b.Pass(6);
        Assert.Equal("更新整份清單", Assert.Single(b.Agents.Answers).Answer.Answers!["要更新哪些列？"]);
        Assert.Equal(DetailTab.Spec, b.Page.SelectedTab);
    });

    // ---------- wait-card.first-tab ----------

    [Fact]
    [Trait("AC", "wait-card.first-tab")]
    public void AWaitingQuestion_OpensThePageAt概要_AndOneThatComesLaterChangesNoTab() => Run(
        b =>
        {
            Assert.Equal(DetailTab.Summary, b.Page.SelectedTab);

            b.Page.Open("w2");
            Assert.Equal(DetailTab.Spec, b.Page.SelectedTab);

            b.Withdraw("q");
            b.Page.Open("w1");
            Assert.Equal(DetailTab.Spec, b.Page.SelectedTab);
            b.Ask("q2", Scope);
            Assert.Equal(DetailTab.Spec, b.Page.SelectedTab);
        },
        b => b.Ask("q", Scope),
        "spec");

    // ---------- wait-card.send-failed ----------

    [Fact]
    [Trait("AC", "wait-card.send-failed")]
    public void AnswersThatDoNotArrive_StayOnTheCard_AndCanBeSentAgain() => Run(b =>
    {
        b.Read(Req(open: [Open("a", "Q a?", ["x", "y"])]));
        b.Pass(0.5);
        b.Click("DetailOpenCardOption-w1-a-1");
        b.Conversations.Result = false;

        b.Click("DetailWaitCardSendButton");

        Assert.StartsWith("沒有送出：", b.Text("DetailWaitCardErrorText"), StringComparison.Ordinal);
        Assert.Equal("再送一次", b.Text("DetailWaitCardSendButton"));
        Assert.True(b.IsPicked("DetailOpenCardOption-w1-a-1"));

        b.Conversations.Result = true;
        b.Click("DetailWaitCardSendButton");

        Assert.False(b.Shows(Card));
        Assert.Contains("Q a? → y", b.AllText(), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "wait-card.send-failed")]
    public void AnAnswerTheAgentRefuses_SaysSoInsideTheCard() => Run(b =>
    {
        b.Ask("q", Scope, Notice);
        b.Click(FirstB);
        b.Click(SecondA);
        b.Agents.Refuses = true;

        b.Click("DetailQuestionSend-q");

        Assert.True(b.IsInCard("DetailQuestionSendError-q"));
        Assert.True(b.IsPicked(FirstB));
    });

    // ---------- wait-card.review-jump ----------

    [Fact]
    [Trait("AC", "wait-card.review-jump")]
    public void ASpecReview_TakesThePlaceOfTheAnsweredCard_AndGoesToTheFirstItem() => Run(b =>
    {
        b.Read(Req(decisions: [StopHarness.NeededDecision("first", "D1"), StopHarness.NeededDecision("second", "D2")]));
        b.Ask("q", Scope, Notice);
        b.StopAt(StopHarness.SpecMid());
        Assert.True(b.Shows(Card));
        b.Click(FirstB);
        b.Click(SecondA);
        b.Click("DetailQuestionSend-q");
        var targets = new List<string>();
        b.Page.Review.ScrollRequested += (_, id) => targets.Add(id);

        Assert.False(b.Shows(Card));
        Assert.True(b.Shows("DetailBanner"));
        b.Click("DetailBannerAction");

        Assert.Equal(DetailTab.Spec, b.Page.SelectedTab);
        Assert.Contains("first", Assert.Single(targets), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "wait-card.review-jump")]
    public void AMockupReview_TakesThePlaceOfTheAnsweredCard_AndGoesToTheWaitingVersion() => Run(b =>
    {
        b.Ask("q", Scope, Notice);
        b.StopAt(StopHarness.MockupStop(2));
        Assert.True(b.Shows(Card));
        b.Click(FirstB);
        b.Click(SecondA);
        b.Click("DetailQuestionSend-q");

        Assert.False(b.Shows(Card));
        b.Click("DetailBannerAction");

        Assert.Equal(DetailTab.Sketch, b.Page.SelectedTab);
        Assert.Equal(2, Assert.Single(b.Page.Sketch.Mockups, m => m.IsWaiting).Version);
    });

    // ---------- wait-card.cancelled ----------

    [Fact]
    [Trait("AC", "wait-card.cancelled")]
    public void ACancelledQuestion_IsALineAboveTheNextCard_ThatOpensAndCloses() => Run(b =>
    {
        b.Ask("q", Scope, Notice);
        b.Click(FirstB);
        b.AskCommand("p");

        b.Withdraw("q");

        Assert.True(b.IsInCard("DetailPermission-p"));
        Assert.True(b.Top("DetailCancelledToggle-q") < b.Top("DetailPermission-p"));
        Assert.False(b.Shows("DetailQuestionCancelled-q"));
        Assert.False(b.Shows(More));

        b.Click("DetailCancelledToggle-q");
        var kept = b.Text("DetailQuestionCancelled-q");
        Assert.Contains("更新整份清單", kept, StringComparison.Ordinal);
        Assert.Contains("沒有送出", kept, StringComparison.Ordinal);
        b.Click("DetailQuestionCopyAnswer-q");
        Assert.Contains("更新整份清單", b.Clipboard.Text, StringComparison.Ordinal);

        b.Click("DetailQuestionDismiss-q");
        Assert.False(b.Shows("DetailCancelledToggle-q"));
        Assert.True(b.IsInCard("DetailPermission-p"));
        Assert.Empty(b.Agents.Answers);
    });

    // ---------- wait-card.countdown-focus ----------

    [Fact]
    [Trait("AC", "wait-card.countdown-focus")]
    public void WhenTheCountdownEnds_TheFocusOnTheCard_GoesToTheReceipt() => Run(b =>
    {
        b.Ask("q", Scope);
        b[FirstB].Focus();
        ViewHost.Press(Key.Enter);
        Assert.True(b.IsInCard("DetailQuestionCountdown-q"));

        b.Pass(6);

        Assert.Single(b.Agents.Answers);
        Assert.Equal(Receipt, ViewHost.Focused);
    });

    [Fact]
    [Trait("AC", "wait-card.countdown-focus")]
    public void WhenTheCountdownEnds_AFocusElsewhereStays() => Run(
        b =>
        {
            b.Ask("q", Scope);
            b.Click(FirstB);
            Assert.True(b.IsInCard("DetailQuestionCountdown-q"));
            b.Select(DetailTab.Spec);
            b.Click("ReviewSubmit");
            b["ReviewOverallComment"].Focus();

            b.Pass(6);

            Assert.Single(b.Agents.Answers);
            Assert.Equal("ReviewOverallComment", ViewHost.Focused);
        },
        WithDraftComment);

    /// <summary>One comment of the developer that is not sent yet.</summary>
    internal static void WithDraftComment(OneCardBench b) => b.Reviews.Files[Ws("w1").Path] =
        new ReviewFile(2, [new ReviewComment("c1", "goal", "The goal", "note", CommentState.Draft, null, false, Now, null)], [], null);
}
