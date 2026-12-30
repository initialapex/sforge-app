using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>A step marked as not applicable: "不適用：&lt;reason&gt;", and the step as it was written.</summary>
public sealed record SkippedStepViewModel(string Id, string ReasonText, string StepText);

/// <summary>What must not be missed at the top of 概要 (exceptions-visible decision). <see cref="ChecksText"/> is null when no check failed.</summary>
public sealed record DetailExceptionsViewModel(string Name, string? ChecksText, string CheckIds, string ShowChecksText, IReadOnlyList<SkippedStepViewModel> Steps)
{
    // The CLI writes this before the reason of a skipped step; agents write it once more.
    private const string NotApplicable = "n/a";

    // Equal content is equal, so that an unchanged one keeps its controls.
    public bool Equals(DetailExceptionsViewModel? other) =>
        other is not null && Name == other.Name && ChecksText == other.ChecksText && CheckIds == other.CheckIds
        && ShowChecksText == other.ShowChecksText && Steps.SequenceEqual(other.Steps);

    public override int GetHashCode() => HashCode.Combine(Name, ChecksText, CheckIds, ShowChecksText, Steps.Count);

    /// <summary>Null when there is nothing to show.</summary>
    internal static DetailExceptionsViewModel? Of(Localizer localizer, IEnumerable<CheckCaseViewModel> checks, ProgressView progress)
    {
        List<string> failed = [.. checks.Where(c => c.Result == CaseResult.Fail).Select(c => c.Id)];
        List<SkippedStepViewModel> steps = [.. progress.Steps.Where(s => s.Status == "na").Select(s => new SkippedStepViewModel(s.Id, Reason(localizer, s.Note), $"{s.Id} {s.Text}"))];
        return failed.Count == 0 && steps.Count == 0
            ? null
            : new DetailExceptionsViewModel(
                localizer.Get("wsExceptions.name"),
                failed.Count == 0 ? null : localizer.Format("wsExceptions.checks", failed.Count),
                string.Join(localizer.Get("ask.headerSep"), failed),
                localizer.Get("wsExceptions.showChecks"),
                steps);
    }

    private static string Reason(Localizer localizer, string? note)
    {
        var reason = note?.Trim() ?? string.Empty;
        while (reason.StartsWith(NotApplicable, StringComparison.OrdinalIgnoreCase))
        {
            reason = reason[NotApplicable.Length..].TrimStart(':', '：', ' ');
        }

        return reason.Length > 0 ? localizer.Format("wsExceptions.skipped", reason) : localizer.Get("wsExceptions.skippedSilent");
    }
}
