using System.Windows;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>What the old banner let the developer do is still there, below the shared block; its own button leads there.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageActionsTests
{
    private static bool HasFocus(AppBench b, string id) => b[id].IsKeyboardFocusWithin;

    [Fact]
    [Trait("AC", "stage.actions-kept")]
    public void AQuestion_HasItsCard_AndTheButtonLeadsToIt() => Run((b, s) =>
    {
        s.AskTwo();
        Assert.True(b.Shows("DetailWaitCard"));
        Assert.True(b.Shows("DetailQuestionCard-q-1"));

        b.Click("status-go");
        Assert.True(HasFocus(b, "DetailWaitCard"));

        s.ShowChat();
        var before = b.RightPosted.Count;
        b.Click("status-go");
        Assert.Contains(new FocusMessage(ChatFocus.Permission), s.Posted(before));
        Assert.True(b.Shows("ChatWebView"));
    });

    [Fact]
    [Trait("AC", "stage.actions-kept")]
    public void APermission_CanBeAllowed_OnTheCardThatTheButtonLeadsTo() => Run((b, s) =>
    {
        s.Start("v", "verifier", "驗收案例");
        s.AskPermission("v");

        b.Click("status-go");
        Assert.True(HasFocus(b, "DetailWaitCard"));

        b.Click("DetailPermissionAllow-p");
        Assert.Equal(["p"], b.Answered);
    });

    [Fact]
    [Trait("AC", "stage.actions-kept")]
    public void ALeadThatStopped_CanBeAnswered_OrDismissed() => Run(
        (b, s) =>
        {
            s.Stop("Which one?");
            Assert.True(b.Shows("status-text"));
            Assert.Contains("Which one?", b.Text("DetailPausedText"), StringComparison.Ordinal);

            b.Type("DetailPausedReply", "The second one");
            b.Click("DetailPausedSend");
            Assert.Equal("The second one", b.Claudes[0].Sent[^1]);
            Assert.False(b.Shows("DetailPausedReply"));

            s.Stop("Done.");
            b.Click("DetailDismiss");
            Assert.False(b.Shows("DetailPausedReply"));
            Assert.DoesNotContain("lead 停下來了", b.NameOf("status-text"), StringComparison.Ordinal);
        },
        hasClaude: true);

    [Fact]
    [Trait("AC", "stage.actions-kept")]
    public void ACrash_CanBeRestarted_AndTheButtonShowsTheReason() => Run((b, s) =>
    {
        s.Crash();
        Assert.True(b.Shows("DetailRestart"));
        Assert.True(b.Shows("DetailDismiss"));

        b.Click("status-go");
        b.WaitFor("ChatWebView");
        AppBench.Until(() => b.RightPosted.Contains(new FocusMessage(ChatFocus.End)), "The way to the end of the conversation");

        b.Click("DetailShowContent");
        b.Click("DetailDismiss");
        Assert.False(b.Shows("DetailRestart"));
    });

    [Fact]
    [Trait("AC", "stage.actions-kept")]
    public void AMergedWorkspace_CanBeClosed() => Run((b, s) =>
    {
        s.EndTurn();
        s.Put(new BenchWork(Id, "pr") { IsMerged = true });
        Assert.StartsWith("已結案", b.NameOf("status-text"), StringComparison.Ordinal);

        b.Click("DetailClose");
        b.WaitFor("DetailCloseConfirm");
    });

    [Fact]
    [Trait("AC", "stage.actions-kept")]
    public void AnOpenPullRequest_CanBeOpened() => Run(
        (b, s) =>
        {
            const string Url = "https://github.com/o/r/pull/62";
            var ask = DecisionBench.AskOf("r", new AskedQuestion("PR", $"PR is open: {Url}. Merged?", new("已合併，結案"), new("要再改"))) with { SessionId = s.Session };
            b.Hub.Apply(new PermissionRequested(ask, AppBench.Now));
            s.Resolve("r");
            s.EndTurn();
            Assert.Equal("需要你 PR #62 已開好，還沒合併", b.NameOf("status-text"));

            b.Click("DetailOpenPr");
            Assert.Equal([Url], b.Links.Opened);
        },
        new BenchWork(Id, "pr"));

    [Fact]
    [Trait("AC", "stage.actions-kept")]
    public void AnswersThatTheLeadDidNotTake_CanBeSentAgain() => Run((b, s) =>
    {
        b.Hub.Apply(new DetailsRead(Id, DetailHarness.Req(open: [DetailHarness.Open("a")]), null, AppBench.Now));
        b.Hub.Apply(new DraftSent(Id, new Dictionary<string, CardAnswer> { ["a"] = new(0, null) }, AppBench.Now));
        s.EndTurn();

        Assert.True(b.Shows("status-text"));
        Assert.Contains("agent 還沒收下你的答案", b.Text("DetailNotTaken"), StringComparison.Ordinal);
        Assert.True(b.Shows("DetailResend"));
    });
}
