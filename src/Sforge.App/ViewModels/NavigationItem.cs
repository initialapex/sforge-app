using CommunityToolkit.Mvvm.ComponentModel;

namespace Sforge.App.ViewModels;

/// <summary>One destination of the navigation rail, with an optional count of what waits (count-scope).</summary>
public sealed partial class NavigationItem(string title, string icon, string automationId, Action navigate) : ObservableObject
{
    public string Title { get; } = title;

    /// <summary>PackIcon kind name, so the ViewModel does not reference the toolkit.</summary>
    public string Icon { get; } = icon;

    public string AutomationId { get; } = automationId;

    /// <summary>The number shown on the item; 0 shows none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCount))]
    private int _count;

    /// <summary>The name screen readers read: the title, plus the count when there is one ("工作區，6 件等你").</summary>
    [ObservableProperty]
    private string _accessibleName = title;

    public bool HasCount => Count > 0;

    /// <summary>
    /// True when another item's number includes this one's: it is drawn hollow, so that nobody adds the two up
    /// (count-scope).
    /// </summary>
    public bool IsCountIncluded { get; init; }

    /// <summary>True for 新工作: drawn as a button, not as a page (new-task-button-place).</summary>
    public bool IsAction { get; init; }

    /// <summary>What the count means, and the shortcut that shows the page; null when there is neither.</summary>
    [ObservableProperty]
    private string? _toolTipText;

    public void Navigate() => navigate();
}
