using CommunityToolkit.Mvvm.ComponentModel;

namespace Sforge.App.ViewModels;

/// <summary>One destination of the navigation rail, with an optional count (the inbox's, rail-count decision).</summary>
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

    /// <summary>The name screen readers read: the title, plus the count when there is one ("收件匣，9 件待處理").</summary>
    [ObservableProperty]
    private string _accessibleName = title;

    public bool HasCount => Count > 0;

    /// <summary>The shortcut that shows the page; null when it has none.</summary>
    public string? ToolTipText { get; init; }

    public void Navigate() => navigate();
}
