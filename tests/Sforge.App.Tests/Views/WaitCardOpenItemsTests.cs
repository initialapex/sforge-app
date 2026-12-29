using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The Open entries of the spec are answered on the card too, with the drafts of the 規格 tab (card-scope, open-send).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class WaitCardOpenItemsTests
{
    private const string AY = "DetailOpenCardOption-w1-a-1";
    private const string BX = "DetailOpenCardOption-w1-b-0";

    // a and b can be answered; c waits for a. The 規格 tab has a comment that is not sent.
    private static void Run(Action<OneCardBench> test) => OneCardBench.Run(
        () => new OneCardBench(req: Req(open: [Open("a", "Q a?", ["x", "y"]), Open("b", "Q b?", ["x", "y"]), Open("c", "Q c?", ["x", "y"], after: "a")])),
        WaitCardTests.WithDraftComment,
        test);

    private static DecisionCardViewModel OfTheSpecTab(OneCardBench b, string slug) =>
        Assert.Single(Assert.IsType<DecisionGroupViewModel>(b.Page.OpenGroup).Cards, c => c.Slug == slug);

    [Fact]
    [Trait("AC", "wait-card.open-items")]
    public void BothEntries_AreOnOneCard_ThatSaysTheCommentIsNotSent() => Run(b =>
    {
        Assert.True(b.IsInCard("DetailOpenCard-w1-a"));
        Assert.True(b.IsInCard("DetailOpenCard-w1-b"));
        Assert.Contains("規格分頁有 1 則留言還沒送出，這次只送答案。", b.Text("DetailWaitCardHintText"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "wait-card.open-items")]
    public void ALockedEntry_IsNotOnTheCard_AndNotCounted() => Run(b =>
    {
        Assert.Contains("還有 2 題沒回答", b.Text("DetailWaitCard"), StringComparison.Ordinal);
        Assert.False(b.Shows("DetailOpenCard-w1-c"));
    });

    [Fact]
    [Trait("AC", "wait-card.open-items")]
    public void APick_ShowsOnTheSpecTabToo() => Run(b =>
    {
        b.Click(AY);

        Assert.True(OfTheSpecTab(b, "a").Options[1].IsSelected);
        Assert.False(b["DetailWaitCardSendButton"].IsEnabled);
    });

    [Fact]
    [Trait("AC", "wait-card.open-items")]
    public void Send_GivesTheAgentOneMessage_ALinePerQuestion_AndKeepsTheComment() => Run(b =>
    {
        b.Click(AY);
        b.Click(BX);

        b.Click("DetailWaitCardSendButton");

        var (workspace, text) = Assert.Single(b.Conversations.Sent);
        Assert.Equal("w1", workspace);
        Assert.Contains("- a（Q a?）：y\n- b（Q b?）：x", text, StringComparison.Ordinal);
        Assert.DoesNotContain("note", text, StringComparison.Ordinal);
        Assert.Equal(CommentState.Draft, Assert.Single(b.Reviews.Files[Ws("w1").Path].Comments).State);
        Assert.Equal(("已送出", "已送出"), (OfTheSpecTab(b, "a").StateText, OfTheSpecTab(b, "b").StateText));
    });
}
