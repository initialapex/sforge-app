using Sforge.App.Core.Cli;

namespace Sforge.App.Core.Review;

/// <summary>What a commentable line of the 規格 tab shows.</summary>
public enum SpecLineKind
{
    Goal,
    Decision,
    CaseGiven,
    CaseStep,
}

/// <summary>
/// One commentable line of the spec (anchor decision): its <see cref="Anchor"/> is Goal, Decision-{slug},
/// CaseGiven-{caseId} or CaseStep-{caseId}-{n} (n from 1). <see cref="Detail"/> is a Decision's why, otherwise null.
/// </summary>
public sealed record SpecLine(string Anchor, SpecLineKind Kind, string Text, string? Detail);

/// <summary>Builds the commentable lines of a req: Goal, then Decisions, then each case's Given and steps.</summary>
public static class SpecLines
{
    public static IReadOnlyList<SpecLine> From(ReqView req)
    {
        ArgumentNullException.ThrowIfNull(req);
        var lines = new List<SpecLine> { new("Goal", SpecLineKind.Goal, req.Goal ?? string.Empty, null) };
        foreach (var decision in req.Decisions)
        {
            lines.Add(new SpecLine("Decision-" + decision.Name, SpecLineKind.Decision, decision.Decision ?? string.Empty, decision.Why));
        }

        foreach (var acceptance in req.Acceptance)
        {
            // A case without a Given has no Given line; its steps still have theirs.
            if (!string.IsNullOrEmpty(acceptance.Given))
            {
                lines.Add(new SpecLine("CaseGiven-" + acceptance.Id, SpecLineKind.CaseGiven, acceptance.Given, null));
            }

            for (var i = 0; i < acceptance.Steps.Count; i++)
            {
                lines.Add(new SpecLine($"CaseStep-{acceptance.Id}-{i + 1}", SpecLineKind.CaseStep, acceptance.Steps[i], null));
            }
        }

        return lines;
    }
}
