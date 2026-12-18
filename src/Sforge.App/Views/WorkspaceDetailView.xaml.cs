using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

public partial class WorkspaceDetailView : UserControl
{
    // How long 到卡片's flash, or its still thick border without animations, stays on the card (workshop-answer-v1).
    private static readonly TimeSpan FlashTime = TimeSpan.FromSeconds(1.2);

    public WorkspaceDetailView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is WorkspaceDetailViewModel old)
        {
            old.FocusCardRequested -= OnFocusCard;
        }

        if (e.NewValue is WorkspaceDetailViewModel page)
        {
            page.FocusCardRequested += OnFocusCard;
        }
    }

    // 到卡片 (workshop-answer-design): once 概要 is laid out, the card scrolls into view, its border flashes once, and the
    // focus goes to its first option, or a permission card's 拒絕….
    private void OnFocusCard(object? sender, string requestId) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusCard(requestId));

    private void FocusCard(string requestId)
    {
        var ids = new[] { "DetailQuestion-" + requestId, "DetailPermission-" + requestId };
        if (Descendants(AgentCardList).OfType<GroupBox>().FirstOrDefault(g => ids.Contains(AutomationProperties.GetAutomationId(g))) is not { } card)
        {
            return;
        }

        card.BringIntoView();
        if (Descendants(card).OfType<Border>().FirstOrDefault() is { } frame)
        {
            Flash(frame);
        }

        var deny = "DetailPermissionDeny-" + requestId;
        var target = Descendants(card).OfType<Control>().FirstOrDefault(c =>
            c.IsVisible && (c is ToggleButton || (c is Button && AutomationProperties.GetAutomationId(c) == deny)));
        target?.Focus();
    }

    // One flash of a thick attention border that fades back; without animations the thick border stays still for the
    // same time. The card's own style comes back after it.
    private static void Flash(Border frame)
    {
        if (frame.TryFindResource("App.Brush.Attention") is Brush attention)
        {
            frame.SetValue(Border.BorderBrushProperty, attention);
        }

        var thick = new Thickness(3);
        if (SystemParameters.ClientAreaAnimation)
        {
            frame.BeginAnimation(Border.BorderThicknessProperty, new ThicknessAnimation(thick, frame.BorderThickness, new Duration(FlashTime)));
        }
        else
        {
            frame.SetValue(Border.BorderThicknessProperty, thick);
        }

        var timer = new DispatcherTimer(DispatcherPriority.Background, frame.Dispatcher) { Interval = FlashTime };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.BeginAnimation(Border.BorderThicknessProperty, null);
            frame.ClearValue(Border.BorderThicknessProperty);
            frame.ClearValue(Border.BorderBrushProperty);
        };
        timer.Start();
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }

    // A section chip of the review bar scrolls its section to the top of the spec (view-only behavior); a section
    // that 只看變更 hid whole scrolls to the line that says so.
    private void OnSectionChip(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string key }
            && (Shown("SpecSection_" + key) ?? Shown("SpecSection_" + key + "Hidden")) is { } section)
        {
            var top = section.TransformToAncestor(Scroller).Transform(new Point(0, 0)).Y;
            Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset + top);
        }
    }

    private FrameworkElement? Shown(string name) => FindName(name) is FrameworkElement { IsVisible: true } element ? element : null;

    // The submit panel's overall comment takes the focus when the panel opens.
    private void OnFocusWhenShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement { IsLoaded: true } element)
        {
            // After layout: a control that has just become visible cannot take the focus yet.
            element.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => element.Focus());
        }
    }
}
