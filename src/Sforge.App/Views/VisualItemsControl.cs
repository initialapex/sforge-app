using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Sforge.App.Views;

/// <summary>
/// An ItemsControl whose UI Automation children are its generated elements, not its data items. The ItemsControl
/// peer reuses the item peer of an equal item, with the children of the item's old container: a list rebuilt from
/// equal records (every hub change on the workspace detail) would leave UI Automation with elements that are gone.
/// </summary>
public sealed class VisualItemsControl : ItemsControl
{
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}
