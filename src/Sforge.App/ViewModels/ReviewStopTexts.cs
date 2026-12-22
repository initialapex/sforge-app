using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;

namespace Sforge.App.ViewModels;

/// <summary>What a review stop that waits asks for, in the same words on every page; a spec-mid stop names how many low-confidence items it asks about.</summary>
internal static class ReviewStopTexts
{
    /// <summary>The sentence of the detail page's banner, the inbox and the overview's 等你處理.</summary>
    public static string Sentence(Localizer localizer, ReviewStop stop, int lowConfidence) => stop.Kind switch
    {
        ReviewStopKind.Mockup => localizer.Format("wsBanner.mockupReview", stop.Version ?? 0),
        ReviewStopKind.SpecFinal => localizer.Get("wsBanner.specFinal"),
        _ => localizer.Format("wsBanner.specMid", lowConfidence),
    };

    /// <summary>The badge of the workspace list, which the overview's workspace row repeats (stop-reason-place decision).</summary>
    public static string Badge(Localizer localizer, ReviewStop stop, int lowConfidence) => stop.Kind switch
    {
        ReviewStopKind.Mockup => localizer.Format("workspaces.badge.mockup", stop.Version ?? 0),
        ReviewStopKind.SpecFinal => localizer.Get("workspaces.badge.specFinal"),
        _ => localizer.Format("workspaces.badge.specMid", lowConfidence),
    };

    /// <summary>When the lead asked; null when the stop does not say.</summary>
    public static DateTimeOffset? RequestedAt(ReviewStop stop) => stop.RequestedAt == default ? null : stop.RequestedAt;
}
