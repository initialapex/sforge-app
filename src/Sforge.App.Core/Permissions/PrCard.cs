namespace Sforge.App.Core.Permissions;

/// <summary>Which card of the forge pr phase an AskUserQuestion call is (pr-card-contract).</summary>
public enum PrCardKind
{
    /// <summary>Header <c>PR</c> with a GitHub pull request URL.</summary>
    PullRequest,

    /// <summary>Header <c>MR</c> with a GitLab merge request URL.</summary>
    MergeRequest,

    /// <summary>Header <c>Merge</c>: the local merge of <c>platform: none</c>, class A on option 1.</summary>
    LocalMerge,
}

/// <summary>
/// The PR, MR or Merge card of forge's phases/pr.md (pr-card-contract): a call with one question whose header is exactly
/// <c>PR</c>, <c>MR</c> or <c>Merge</c>. <see cref="MergedLabel"/> is option 1's label (merged, or merge);
/// <see cref="Url"/> and <see cref="Number"/> are set for a PR or MR card only.
/// </summary>
public sealed record PrCard(PrCardKind Kind, string Question, string MergedLabel, string? Url, int? Number)
{
    /// <summary>The card the questions are, or null: not one question, another header, or a PR / MR card without its URL.</summary>
    public static PrCard? Read(IReadOnlyList<AskQuestion> questions) => throw new NotImplementedException();
}
