using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>
/// The agent's prompt items (permission and question) and the inbox's item look, shared by the inbox and the workshop's
/// 概要; merged into each view's resources. <see cref="IdPrefixProperty"/> starts their AutomationIds.
/// </summary>
public partial class AgentCards : ResourceDictionary
{
    /// <summary>
    /// The start of the items' AutomationIds below the element that sets it (inherited): Inbox (the default), or Detail on
    /// the workshop (DetailQuestion-&lt;r&gt;, DetailPermission-&lt;r&gt;).
    /// </summary>
    public static readonly DependencyProperty IdPrefixProperty = DependencyProperty.RegisterAttached(
        "IdPrefix", typeof(string), typeof(AgentCards), new FrameworkPropertyMetadata("Inbox", FrameworkPropertyMetadataOptions.Inherits));

    public AgentCards()
    {
        InitializeComponent();
    }

    public static string GetIdPrefix(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (string)element.GetValue(IdPrefixProperty);
    }

    public static void SetIdPrefix(DependencyObject element, string value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IdPrefixProperty, value);
    }

    // A control that appears on a click (拒絕原因, the 其他 answer, 確定合併到 of the confirm) takes the focus, so the
    // developer types or confirms at once. One already shown when the page loads leaves the focus where it is.
    private void OnFocusWhenShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement { IsLoaded: true } element)
        {
            // After layout: a control that has just become visible cannot take the focus yet.
            element.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => element.Focus());
        }
    }

    // 返回 or Esc closed a Merge card's confirm while the focus was in it: the focus goes back to option 1 of that card.
    // A confirm that sent leaves no card behind, and a pick of another option keeps the focus on that option.
    private void OnConfirmHidden(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not false || sender is not FrameworkElement { IsKeyboardFocusWithin: true } panel
            || ItemOf(panel) is not { } item)
        {
            return;
        }

        item.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (item.IsVisible && FirstOption(item) is { } option)
            {
                option.Focus();
            }
        });
    }

    // The question item around the confirm panel: the nearest GroupBox above it.
    private static GroupBox? ItemOf(DependencyObject panel)
    {
        for (var at = VisualTreeHelper.GetParent(panel); at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is GroupBox item)
            {
                return item;
            }
        }

        return null;
    }

    private static ToggleButton? FirstOption(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as ToggleButton ?? FirstOption(child)) is { } option)
            {
                return option;
            }
        }

        return null;
    }
}
