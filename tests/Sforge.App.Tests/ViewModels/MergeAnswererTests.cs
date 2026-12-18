using System.Text.Json;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The app answers the PR card for the developer once it sees the merge (auto-answer-on-merge).</summary>
public sealed class MergeAnswererTests
{
    internal const string PrQuestion = "PR #41 is open: https://github.com/o/r/pull/41. Tell me when it is merged, or what to change.";

    private static readonly Guid S = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222");

    private readonly DetailHarness _h = new();

    /// <summary>One AskUserQuestion question as claude sends it.</summary>
    internal static PermissionAsked Card(Guid session, string requestId, string header, string question, params string[] labels)
    {
        var input = JsonSerializer.Serialize(new
        {
            questions = new[]
            {
                new { question, header, multiSelect = false, options = labels.Select(l => new { label = l, description = "d " + l }).ToArray() },
            },
        });
        return new PermissionAsked(session, requestId, "AskUserQuestion", "tool-" + requestId, JsonDocument.Parse(input).RootElement.Clone(), PermissionRisk.Normal, [], null);
    }

    internal static PermissionAsked PrCardAsk(Guid session, string requestId) =>
        Card(session, requestId, "PR", PrQuestion, "已合併，結案", "要再改");

    // w1 in phase pr with the app's session S; the answerer runs each answer at once.
    private MergeAnswerer Start()
    {
        _h.List(Ws("w1", "pr"));
        _h.Read("w1", Req(), Verify());
        _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        return new MergeAnswerer(_h.Hub, _h.Sessions, run => run());
    }

    private void Merged() => _h.Hub.Apply(new MergesChecked(["w1"], Now));

    [Fact]
    [Trait("AC", "answer.auto-answer")]
    public void AMergedWorkspace_WaitingOnItsPrCard_GetsOption1_FromTheApp()
    {
        using var answerer = Start();
        _h.Hub.Apply(new PermissionRequested(PrCardAsk(S, "pr1"), Now));

        Merged();

        var (requestId, answer) = Assert.Single(_h.Sessions.Answers);
        Assert.Equal("pr1", requestId);
        Assert.True(answer.ByApp);
        Assert.Equal(new Dictionary<string, string> { [PrQuestion] = "已合併，結案" }, answer.Answers);
    }

    [Fact]
    [Trait("AC", "answer.auto-answer")]
    public void ThePrCard_ArrivingAfterTheMerge_IsAnsweredToo()
    {
        using var answerer = Start();
        Merged();

        _h.Hub.Apply(new PermissionRequested(PrCardAsk(S, "pr1"), Now));

        Assert.Equal(["pr1"], _h.Sessions.Answers.Select(a => a.RequestId));
    }

    [Fact]
    [Trait("AC", "answer.auto-answer")]
    public void NotMerged_NothingIsAnswered()
    {
        using var answerer = Start();
        _h.Hub.Apply(new PermissionRequested(PrCardAsk(S, "pr1"), Now));
        _h.Hub.Apply(new MergesChecked([], Now));

        Assert.Empty(_h.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "answer.auto-answer")]
    public void AMergeCard_APlainQuestion_OrAPermission_AreNeverAnswered()
    {
        using var answerer = Start();
        _h.Hub.Apply(new PermissionRequested(Card(S, "m1", "Merge", "Merge feat/w1 into develop now?", "合併", "先不要"), Now));
        _h.Hub.Apply(new PermissionRequested(Card(S, "q1", "範圍", "https://github.com/o/r/pull/41 or not?", "a", "b"), Now));
        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(S, "p1", "git push origin --delete feat/w1", PermissionRisk.Risky), Now));

        Merged();

        Assert.Empty(_h.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "answer.auto-answer")]
    public void TheMergedList_ArrivingAgain_DoesNotAnswerTwice()
    {
        using var answerer = Start();
        _h.Hub.Apply(new PermissionRequested(PrCardAsk(S, "pr1"), Now));

        // The fake does not resolve the prompt, as while the answer is still on its way.
        Merged();
        _h.Hub.Apply(new MergesChecked(["w1"], Now.AddMinutes(5)));

        Assert.Single(_h.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "answer.auto-answer")]
    public void AnotherWorkspacesMerge_LeavesThisCardAlone()
    {
        using var answerer = Start();
        _h.List(Ws("w1", "pr"), Ws("w2", "pr"));
        _h.Hub.Apply(new PermissionRequested(PrCardAsk(S, "pr1"), Now));

        _h.Hub.Apply(new MergesChecked(["w2"], Now));

        Assert.Empty(_h.Sessions.Answers);
    }
}
