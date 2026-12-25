using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Permissions;

namespace Sforge.App.ViewModels;

/// <summary>
/// One option of a decision card (shared-layout): its name, its pros and cons or its description, and whether it is picked.
/// On its own it is an option to read only; those of the cards say what a pick does.
/// </summary>
public partial class DecisionOptionViewModel : ObservableObject
{
    internal DecisionOptionViewModel(DecisionOption option, string automationId, string key, bool isRecommended, DecisionTexts texts)
    {
        Option = option;
        AutomationId = automationId;
        Key = key;
        IsRecommended = isRecommended;
        Texts = texts;
        AccessibleName = isRecommended ? $"{option.Label}, {texts.Recommend}" : option.Label;
        string?[] help = [Line(texts.Pros, option.Pros), Line(texts.Cons, option.Cons), option.Description];
        HelpText = string.Join("\n", help.Where(h => !string.IsNullOrWhiteSpace(h)));
    }

    /// <summary>What the tile shows; the agent gets its <see cref="DecisionOption.Original"/>.</summary>
    public DecisionOption Option { get; }

    public DecisionTexts Texts { get; }

    public string Label => Option.Label;

    /// <summary>建議 shows on it (recommend-visible).</summary>
    public bool IsRecommended { get; }

    /// <summary>What ends the AutomationIds of its parts.</summary>
    public string Key { get; }

    public string AutomationId { get; }

    /// <summary>"class A · 兩步" on option 1 of a Merge card on the workshop; null otherwise.</summary>
    public string? ClassAText { get; init; }

    /// <summary>What a screen reader calls it: the name, and 建議 when it is recommended.</summary>
    public string AccessibleName { get; }

    /// <summary>What a screen reader reads after the name: the pros and cons, or the description; empty without them.</summary>
    public string HelpText { get; }

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => OnPicked(value);

    protected virtual void OnPicked(bool selected)
    {
    }

    private static string? Line(string title, IReadOnlyList<string> items) => items.Count == 0 ? null : $"{title}: {string.Join("; ", items)}";
}
