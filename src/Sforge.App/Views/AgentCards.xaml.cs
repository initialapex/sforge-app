using System.Windows;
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
}
