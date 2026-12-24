using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Hub;

namespace Sforge.App.ViewModels;

/// <summary>The titles and toggles that a question card and the card of an Open entry share (shared-layout).</summary>
public sealed class DecisionTexts
{
    public DecisionTexts(Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        Cause = localizer.Get("decision.cause");
        Background = localizer.Get("decision.background");
        BackgroundShow = localizer.Get("decision.backgroundShow");
        BackgroundHide = localizer.Get("decision.backgroundHide");
        Pros = localizer.Get("decision.pros");
        Cons = localizer.Get("decision.cons");
        Recommend = localizer.Get("inbox.card.recommend");
        Why = localizer.Get("decision.why");
        Unmatched = localizer.Get("decision.unmatched");
        IfWrong = localizer.Get("decision.ifWrong");
        Evidence = localizer.Get("decision.evidence");
        Preview = localizer.Get("decision.preview");
        NotAnswered = localizer.Get("decision.notAnswered");
    }

    public string Cause { get; }

    public string Background { get; }

    /// <summary>展開背景.</summary>
    public string BackgroundShow { get; }

    /// <summary>收起背景.</summary>
    public string BackgroundHide { get; }

    public string Pros { get; }

    public string Cons { get; }

    /// <summary>建議: the mark of the recommended option, and the title of a recommendation that fits none.</summary>
    public string Recommend { get; }

    /// <summary>建議理由.</summary>
    public string Why { get; }

    /// <summary>The line under a recommendation that fits no option.</summary>
    public string Unmatched { get; }

    public string IfWrong { get; }

    public string Evidence { get; }

    /// <summary>依據：預覽, the toggle of an option's preview.</summary>
    public string Preview { get; }

    /// <summary>還沒回答, in the overview of several questions.</summary>
    public string NotAnswered { get; }

    /// <summary>
    /// What a pick says, with the names that the card shows; null while it says nothing. 其他 without text is left out.
    /// </summary>
    internal static string? PickText(DecisionContent content, QuestionPick pick, Localizer localizer)
    {
        var parts = pick.Options.Select(o => content.Options[o].Label);
        if (!string.IsNullOrWhiteSpace(pick.Other))
        {
            parts = parts.Append(pick.Other.Trim());
        }

        return string.Join(localizer.Get("ask.headerSep"), parts) is { Length: > 0 } text ? text : null;
    }
}
