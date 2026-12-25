using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// The agent's prompt items (permission and question) on the workshop's 概要; merged into the view's resources. <see cref="IdPrefixProperty"/> starts their AutomationIds.
/// </summary>
public partial class AgentCards : ResourceDictionary
{
    /// <summary>
    /// The start of the items' AutomationIds below the element that sets it (inherited); Detail by default
    /// (DetailQuestion-&lt;r&gt;, DetailPermission-&lt;r&gt;).
    /// </summary>
    public static readonly DependencyProperty IdPrefixProperty = DependencyProperty.RegisterAttached(
        "IdPrefix", typeof(string), typeof(AgentCards), new FrameworkPropertyMetadata("Detail", FrameworkPropertyMetadataOptions.Inherits));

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

    // A control that appears on a click (拒絕原因) takes the focus, so the
    // developer types at once. One already shown when the page loads leaves the focus where it is.
    private void OnFocusWhenShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement { IsLoaded: true } element)
        {
            // After layout: a control that has just become visible cannot take the focus yet.
            element.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => element.Focus());
        }
    }

    // The answer that came too late was pressed in this card: the focus goes on to 關閉 instead of leaving the card. A card
    // that the developer is not in leaves the focus alone.
    private void OnCloseShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is Button close && ItemOf(close) is { IsKeyboardFocusWithin: true })
        {
            close.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => close.Focus());
        }
    }

    // 取消 or Esc closed the reason box while the focus was in it: the focus goes back to 拒絕….
    private void OnDenyHidden(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false && sender is FrameworkElement { IsKeyboardFocusWithin: true, DataContext: PermissionItemViewModel card } panel
            && ItemOf(panel) is { } item)
        {
            item.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ButtonOf(item, card.DenyCommand)?.Focus());
        }
    }

    private static Button? ButtonOf(DependencyObject root, ICommand command)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child is Button { IsVisible: true } button && button.Command == command ? button : ButtonOf(child, command)) is { } found)
            {
                return found;
            }
        }

        return null;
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
            if (item.IsVisible && DecisionKeys.Options(item).FirstOrDefault() is { } option)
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

    // The overview goes to a question: its first option, or the picked one, takes the focus, and its card shows from the top.
    private void OnIndexRow(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: QuestionCardViewModel question } row || ItemOf(row) is not { } item
            || CardOf(item, "DetailQuestionCard-" + question.Key) is not { } card)
        {
            return;
        }

        var options = DecisionKeys.Options(card).ToList();
        (options.Find(o => o.IsChecked == true) ?? options[0]).Focus();
        card.BringIntoView(new Rect(0, 0, card.ActualWidth, Math.Min(card.ActualHeight, 300)));
    }

    private static FrameworkElement? CardOf(DependencyObject root, string automationId)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child is FrameworkElement element && AutomationProperties.GetAutomationId(element) == automationId ? element : CardOf(child, automationId)) is { } card)
            {
                return card;
            }
        }

        return null;
    }
}
