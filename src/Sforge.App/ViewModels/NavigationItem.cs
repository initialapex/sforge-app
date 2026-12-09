namespace Sforge.App.ViewModels;

/// <summary>One destination of the navigation rail.</summary>
public sealed class NavigationItem(string title, string icon, string automationId, Action navigate)
{
    public string Title { get; } = title;

    /// <summary>PackIcon kind name, so the ViewModel does not reference the toolkit.</summary>
    public string Icon { get; } = icon;

    public string AutomationId { get; } = automationId;

    public void Navigate() => navigate();
}
