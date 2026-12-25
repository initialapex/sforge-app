using System.Globalization;
using System.Text.RegularExpressions;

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
public sealed partial record PrCard(PrCardKind Kind, string Question, string MergedLabel, string? Url, int? Number)
{
    /// <summary>"PR #62" or "MR !17", as the platforms write it; null for a Merge card.</summary>
    public string? Name => Number is { } number ? Kind == PrCardKind.MergeRequest ? $"MR !{number}" : $"PR #{number}" : null;

    /// <summary>The card the questions are, or null: not one question, another header, or a PR / MR card without its URL.</summary>
    public static PrCard? Read(IReadOnlyList<AskQuestion> questions)
    {
        ArgumentNullException.ThrowIfNull(questions);
        if (questions.Count != 1 || questions[0].Options.Count == 0)
        {
            return null;
        }

        var q = questions[0];
        var label = q.Options[0].Label;
        PrCardKind? kind = q.Header switch
        {
            "PR" => PrCardKind.PullRequest,
            "MR" => PrCardKind.MergeRequest,
            "Merge" => PrCardKind.LocalMerge,
            _ => null,
        };
        if (kind is null)
        {
            return null;
        }

        if (kind == PrCardKind.LocalMerge)
        {
            return new PrCard(PrCardKind.LocalMerge, q.Question, label, null, null);
        }

        var link = LinkPattern().Match(q.Question);
        return link.Success && int.TryParse(link.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? new PrCard(kind.Value, q.Question, label, link.Value, number)
            : null;
    }

    // A GitHub pull request or GitLab merge request link; the match ends at its number.
    [GeneratedRegex(@"https?://\S+?/(?:pull|merge_requests)/(?<n>\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex LinkPattern();
}
