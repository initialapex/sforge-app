using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Tests.Permissions;

/// <summary>The PR, MR and Merge cards of forge's pr phase, found by header and link (pr-card-contract).</summary>
public sealed class PrCardTests
{
    private static AskQuestion Q(string header, string question, params string[] labels) =>
        new(header, question, [.. labels.Select(l => new AskOption(l, null))], false);

    [Fact]
    [Trait("AC", "answer.pr-card-read")]
    public void PrHeader_WithAGitHubLink_IsAPullRequestCard()
    {
        const string question = "PR #41 is open: https://github.com/o/r/pull/41. Tell me when it is merged.";
        var card = PrCard.Read([Q("PR", question, "已合併，結案", "要再改")]);

        Assert.Equal(new PrCard(PrCardKind.PullRequest, question, "已合併，結案", "https://github.com/o/r/pull/41", 41), card);
    }

    [Fact]
    [Trait("AC", "answer.pr-card-read")]
    public void MrHeader_WithAGitLabLink_IsAMergeRequestCard()
    {
        const string question = "MR https://gitlab.example.com/g/p/-/merge_requests/7 is open.";
        var card = PrCard.Read([Q("MR", question, "Merged, close", "More changes")]);

        Assert.Equal(new PrCard(PrCardKind.MergeRequest, question, "Merged, close", "https://gitlab.example.com/g/p/-/merge_requests/7", 7), card);
    }

    [Fact]
    [Trait("AC", "answer.pr-card-read")]
    public void MergeHeader_IsTheLocalMergeCard_WithoutALink()
    {
        const string question = "Merge feat/x into develop now?";
        var card = PrCard.Read([Q("Merge", question, "合併", "先不要")]);

        Assert.Equal(new PrCard(PrCardKind.LocalMerge, question, "合併", null, null), card);
    }

    [Theory]
    [Trait("AC", "answer.pr-card-read")]
    [InlineData("PR", "Is the PR merged?")]
    [InlineData("pr", "https://github.com/o/r/pull/41")]
    [InlineData("範圍", "https://github.com/o/r/pull/41")]
    public void OtherHeaders_OrAPrCardWithoutItsLink_AreNoCard(string header, string question) =>
        Assert.Null(PrCard.Read([Q(header, question, "a", "b")]));

    [Fact]
    [Trait("AC", "answer.pr-card-read")]
    public void TwoQuestions_AreNoCard() =>
        Assert.Null(PrCard.Read([Q("PR", "https://github.com/o/r/pull/41", "a", "b"), Q("範圍", "Which?", "a", "b")]));
}
