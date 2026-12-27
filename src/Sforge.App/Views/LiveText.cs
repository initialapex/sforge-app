using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>
/// <c>views:LiveText.Text="{Binding ErrorText}"</c> on a TextBlock: shown only while there is a text, and a screen reader
/// is told of each new one. WPF raises no event for <c>AutomationProperties.LiveSetting</c> itself.
/// </summary>
public static class LiveText
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(LiveText), new PropertyMetadata(string.Empty, OnTextChanged));

    public static string? GetText(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (string?)element.GetValue(TextProperty);
    }

    public static void SetText(DependencyObject element, string? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(TextProperty, value);
    }

    private static void OnTextChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBlock block)
        {
            return;
        }

        var text = e.NewValue as string;
        block.Text = text ?? string.Empty;
        block.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        if (!string.IsNullOrEmpty(text) && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            // After layout: the text has no place in the UI Automation tree before it is shown.
            block.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (block.IsVisible)
                {
                    UIElementAutomationPeer.CreatePeerForElement(block)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                }
            });
        }
    }
}
