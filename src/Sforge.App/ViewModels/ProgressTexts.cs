using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>
/// One step of the summary's Progress; <see cref="Note"/> is set on the current step only. The current step and the
/// top-level step that holds it are both marked <see cref="StepMark.Current"/>; <see cref="IsCurrent"/> tells the
/// current step, which carries the banner's color and <see cref="StateText"/>, the small state word on its right.
/// </summary>
public sealed record ProgressLineViewModel(string Id, int Depth, string Text, StepMark Mark, string? Note)
{
    public bool IsCurrent { get; init; }

    public string? StateText { get; init; }
}

/// <summary>Progress as 概要 shows it: one line, and every step as it was written for who asks (progress-off-summary decision).</summary>
internal static class ProgressTexts
{
    /// <summary>
    /// "第 11 步，共 17 步" of the top-level steps, or where an abandoned workshop stopped, or how many are left when none is
    /// at work; null without steps.
    /// </summary>
    public static string? Line(Localizer localizer, ProgressView progress, bool isMerged = false, bool isAbandoned = false)
    {
        var top = progress.Steps.Where(s => s.Depth == 0).ToList();
        if (top.Count == 0)
        {
            return null;
        }

        if (!isMerged && TopStep(progress) is { } at)
        {
            return localizer.Format(isAbandoned ? "wsProgress.stopped" : "wsProgress.at", top.IndexOf(at) + 1, top.Count);
        }

        var left = top.Count(s => s.Status is not ("done" or "na"));
        return left == 0 ? localizer.Format("wsProgress.allDone", top.Count) : localizer.Format("wsProgress.left", left, top.Count);
    }

    /// <param name="currentText">The state word of the current step; null for a merged workshop, which has none: its archive keeps the steps after the PR as not done.</param>
    public static IReadOnlyList<ProgressLineViewModel> Lines(ProgressView progress, string? currentText)
    {
        var current = currentText is null ? null : Current(progress);
        var top = current is null ? null : TopStep(progress);
        return
        [
            .. progress.Steps.Select(step => new ProgressLineViewModel(step.Id, step.Depth, step.Text, MarkOf(step, step == current || step == top), step == current ? step.Note : null)
            {
                IsCurrent = step == current,
                StateText = step == current ? currentText : null,
            }),
        ];
    }

    private static StepMark MarkOf(StepView step, bool isCurrent) => isCurrent ? StepMark.Current
        : step.Status switch
        {
            "done" => StepMark.Done,
            "na" => StepMark.NotApplicable,
            _ => StepMark.Todo,
        };

    // The step in work: the one doing, else the req's next step; null when every step is done.
    private static StepView? Current(ProgressView progress) =>
        progress.Steps.FirstOrDefault(s => s.Status == "doing")
        ?? (progress.Next is { } next ? progress.Steps.FirstOrDefault(s => s.Id == next) : null);

    // The top-level step that is or holds the current one.
    private static StepView? TopStep(ProgressView progress) =>
        Current(progress) is { } current ? progress.Steps.TakeWhile(s => s != current).Append(current).LastOrDefault(s => s.Depth == 0) : null;
}
