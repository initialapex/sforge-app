using System.Windows.Input;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.Tests.ViewModels;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>What changes by itself while a row is expanded: neither the rows nor the card move under the developer's hands.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class WaitingListTests
{
    private const string Row1 = "OverviewWorkspace-tools-b1";
    private const string Row2 = "OverviewWorkspace-tools-b2";
    private const string Row3 = "OverviewWorkspace-tools-b3";
    private const string Card1 = "OverviewCard-tools-b1";
    private const string Card2 = "OverviewCard-tools-b2";
    private const string Apply = "OverviewApplyOrder";
    private const string Handled1 = "OverviewHandled-tools-b1";
    private const string Next1 = "OverviewHandledNext-tools-b1";
    private const string More = "DetailWaitCardMoreText";

    // ---------- waiting-list.frozen ----------

    // b1 and b2 wait for the developer, b3 for a check, which is less urgent, and b4 for nothing.
    private static void FourRows(InPlaceBench b)
    {
        b.H.Put(B, new Shop("b1"), new Shop("b2"), new Shop("b3", "verify") { ManualCases = 1 }, new Shop("b4"));
        b.AskCommand(B, "b1", "p1");
        b.AskCommand(B, "b2", "p2");
    }

    // b2 is expanded and the hands are off the list; then b1 is handled elsewhere and b4 begins to wait.
    private static object ExpandAndChange(InPlaceBench b)
    {
        b.Click(Row2);
        b.LeaveList();
        var card = b.In(Card2, "DetailPermission-p2");
        b.Withdraw("p1");
        b.AskCommand(B, "b4", "p4");
        return card;
    }

    [Fact]
    [Trait("AC", "waiting-list.frozen")]
    public void WhileARowIsExpanded_TheRowsAndTheCardStay_AndTheCountFollows() => InPlaceBench.Run(FourRows, b =>
    {
        var rows = b.Rows;
        b.Click(Row2);
        b.LeaveList();
        var card = b.In(Card2, "DetailPermission-p2");

        b.AskCommand(B, "b4", "p4");
        Assert.Equal((4, "4 件等你"), (b.H.Overview.WaitingCount, b.Text("OverviewWaitingCount")));
        b.Withdraw("p1");
        Assert.Equal((3, "3 件等你"), (b.H.Overview.WaitingCount, b.Text("OverviewWaitingCount")));

        Assert.Equal(rows, b.Rows);
        Assert.Same(card, b.In(Card2, "DetailPermission-p2"));
        Assert.True(b.Shows(Apply));
    });

    [Theory]
    [Trait("AC", "waiting-list.frozen")]
    [InlineData("button")]
    [InlineData("F5")]
    public void TheNewOrder_IsTakenOnRequest_AndTheSameRowStaysExpanded(string how) => InPlaceBench.Run(FourRows, b =>
    {
        ExpandAndChange(b);
        Assert.Equal(Row1, b.Rows[0]);

        if (how == "button")
        {
            b.Click(Apply);
        }
        else
        {
            b.H.Window.RefreshOverviewCommand.Execute(null);
            ViewHost.Drain();
        }

        Assert.Equal([Row2, "OverviewWorkspace-tools-b4", Row3, Row1], b.Rows);
        b.In(Card2, "DetailPermission-p2");
        Assert.False(b.Shows(Apply));
    });

    [Fact]
    [Trait("AC", "waiting-list.frozen")]
    public void Collapsing_TakesTheNewOrder() => InPlaceBench.Run(FourRows, b =>
    {
        ExpandAndChange(b);
        Assert.True(b.Shows(Card2));

        b.Click(Row2);
        b.LeaveList();

        Assert.False(b.Shows(Card2));
        Assert.Equal([Row2, "OverviewWorkspace-tools-b4", Row3, Row1], b.Rows);
    });

    // ---------- waiting-list.handled-elsewhere ----------

    [Fact]
    [Trait("AC", "waiting-list.handled-elsewhere")]
    public void AQuestionThatWasCancelled_StaysWithItsText_UntilTheDeveloperGoesOn() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1") { Questions = 1 }, new Shop("b2"));
            b.Ask(B, "b1", "q", Scope, Notice);
            b.AskCommand(B, "b2", "p2");
        },
        b =>
        {
            b.Click(Row1);
            b.Click("DetailQuestionOther-q-0");
            b.Type("DetailQuestionOtherText-q-0", "先問客戶");

            b.Withdraw("q");

            b.In(Card1, "DetailQuestionCancelled-q");
            Assert.False(string.IsNullOrWhiteSpace(b.Text(Handled1)));
            Assert.Contains("先問客戶", b.Text(Card1), StringComparison.Ordinal);
            Assert.False(b.Shows("DetailOpenCards"));

            b.Click(Next1);
            b.In(Card1, "DetailOpenCards");
            Assert.False(b.Shows(Handled1));
        });

    [Fact]
    [Trait("AC", "waiting-list.handled-elsewhere")]
    public void WhenTheAppAnswered_TheRowSaysSo_AndNextGoesToTheNextRow() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1", "pr"), new Shop("b2"));
            b.Prompt(MergeAnswererTests.PrCardAsk(b.SessionOf(B, "b1"), "pr1"));
            b.AskCommand(B, "b2", "p2");
        },
        b =>
        {
            b.Click(Row1);
            var question = b.Hub.State.In(B)!.Permissions.First(p => p.Ask.RequestId == "pr1").Ask.Questions![0];
            var answer = PermissionAnswer.Answered(new Dictionary<string, string> { [question.Question] = question.Options[0].Label }) with { ByApp = true };
            b.Hub.Apply(new Sforge.App.Core.Hub.PermissionResolved("pr1", b.H.Time.GetUtcNow()) { Answer = answer });
            ViewHost.Drain();

            Assert.True(b.Shows(Card1));
            Assert.Contains("app 已替你回答", b.Text(Handled1), StringComparison.Ordinal);

            b.Click(Next1);
            Assert.False(b.Shows(Card1));
            Assert.Equal(Row2, ViewHost.Focused);
            Assert.False(b.Shows(Card2));
        });

    // ---------- waiting-list.late-card ----------

    private static void OneCommand(InPlaceBench b)
    {
        b.H.Put(B, new Shop("b1"));
        b.AskCommand(B, "b1", "p1");
    }

    [Fact]
    [Trait("AC", "waiting-list.late-card")]
    public void AnotherPrompt_OnlyCountsUp_AndHoldsForHalfASecondWhenItComes() => InPlaceBench.Run(OneCommand, b =>
    {
        b.Click(Row1);
        var card = b.In(Card1, "DetailPermission-p1");
        b.Focus("DetailPermissionDeny-p1");

        b.AskCommand(B, "b1", "p2");
        Assert.Same(card, b.In(Card1, "DetailPermission-p1"));
        Assert.Equal("DetailPermissionDeny-p1", ViewHost.Focused);
        Assert.Equal("另有 1 件", b.Text(More));

        b.Click("DetailPermissionAllow-p1");
        b.In(Card1, "DetailPermission-p2");
        b.Enter("DetailPermissionAllow-p2");
        Assert.Equal(["p1"], b.H.Sessions.Answers.Select(a => a.RequestId));

        b.Pass(0.5);
        b.Enter("DetailPermissionAllow-p2");
        Assert.Equal(["p1", "p2"], b.H.Sessions.Answers.Select(a => a.RequestId));
    });

    [Fact]
    [Trait("AC", "waiting-list.late-card")]
    public void ARowTheDeveloperExpands_TakesAPressAtOnce() => InPlaceBench.Run(OneCommand, b =>
    {
        b.Enter(Row1);
        b.In("OverviewCard-tools-b1", "DetailPermissionAllow-p1");
        b.Enter("DetailPermissionAllow-p1");

        Assert.Equal(["p1"], b.H.Sessions.Answers.Select(a => a.RequestId));
    });
}
