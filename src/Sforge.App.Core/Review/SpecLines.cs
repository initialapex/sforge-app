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
    public static IReadOnlyList<SpecLine> From(ReqView req) => throw new NotImplementedException();
}
