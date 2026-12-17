using Sforge.App.Core.Cli;
using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>The commentable lines of the 規格 tab and their anchors (anchor decision).</summary>
public sealed class SpecLinesTests
{
    private static readonly Dictionary<string, string> NoFields = [];

    private static ReqView Req(string goal, DecisionView[] decisions, CaseView[] cases) =>
        new(@"C:\w\.sforge\req.md", NoFields, goal, decisions, cases, [], new ProgressView([], null, 0, 0));

    private static DecisionView Decision(string name, string decision, string? why) =>
        new(name, decision, why, "developer", null, null, NoFields);

    private static CaseView Case(string id, string? given, params string[] steps) =>
        new(id, "auto", "no", given, steps, null, NoFields);

    [Fact]
    [Trait("AC", "spec-review.lines")]
    public void From_GivesGoalDecisionsThenEachCaseGivenAndSteps_InOrder()
    {
        var req = Req(
            "Comment on the spec",
            [Decision("render-tech", "stay WPF", "items 4 and 7"), Decision("store", "review.json", null)],
            [Case("a.one", "A workspace", "add -> draft", "send -> sent"), Case("a.two", null, "only step")]);

        var lines = SpecLines.From(req);

        Assert.Equal(
            ["Goal", "Decision-render-tech", "Decision-store", "CaseGiven-a.one", "CaseStep-a.one-1", "CaseStep-a.one-2", "CaseStep-a.two-1"],
            lines.Select(l => l.Anchor));
        Assert.Equal(
            [SpecLineKind.Goal, SpecLineKind.Decision, SpecLineKind.Decision, SpecLineKind.CaseGiven, SpecLineKind.CaseStep, SpecLineKind.CaseStep, SpecLineKind.CaseStep],
            lines.Select(l => l.Kind));
    }

    [Fact]
    [Trait("AC", "spec-review.lines")]
    public void From_ADecisionLine_HoldsItsDecisionAndItsWhy()
    {
        var lines = SpecLines.From(Req("G", [Decision("render-tech", "stay WPF", "items 4 and 7")], []));

        var line = Assert.Single(lines, l => l.Anchor == "Decision-render-tech");
        Assert.Equal("stay WPF", line.Text);
        Assert.Equal("items 4 and 7", line.Detail);
    }

    [Fact]
    [Trait("AC", "spec-review.lines")]
    public void From_CaseLines_HoldTheGivenAndTheStepText()
    {
        var lines = SpecLines.From(Req("G", [], [Case("a.one", "A workspace", "add -> draft")]));

        Assert.Equal("G", Assert.Single(lines, l => l.Anchor == "Goal").Text);
        Assert.Equal("A workspace", Assert.Single(lines, l => l.Anchor == "CaseGiven-a.one").Text);
        Assert.Equal("add -> draft", Assert.Single(lines, l => l.Anchor == "CaseStep-a.one-1").Text);
    }
}
