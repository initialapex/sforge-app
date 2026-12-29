using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// What each new step of the question of 收尾 does to the page, set on the border around its <see cref="TextAndActionsPanel"/>:
/// the question scrolls into view. The page moves the focus itself. Until the step stood in its place for a moment, it takes
/// no press of the mouse: it may have come under the pointer between the two clicks of a double click.
/// </summary>
public static class CloseQuestion
{
    public static readonly DependencyProperty StripProperty = DependencyProperty.RegisterAttached(
        "Strip", typeof(CloseStrip), typeof(CloseQuestion), new PropertyMetadata(null, OnStripChanged));

    /// <summary>As long as the slowest double click that Windows takes by default.</summary>
    private const int SettleMilliseconds = 500;

    // Since when each step stands in its place, as Environment.TickCount. By the step, so a page that is drawn anew goes on with it.
    private static readonly ConditionalWeakTable<CloseStrip, object> InPlaceSince = [];

    public static CloseStrip? GetStrip(DependencyObject element) => (CloseStrip?)element.GetValue(StripProperty);

    public static void SetStrip(DependencyObject element, CloseStrip? value) => element.SetValue(StripProperty, value);

    private static void OnStripChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not CloseStrip { IsClosing: false } step || d is not Border question)
        {
            return;
        }

        question.PreviewMouseDown -= OnPreviewMouseDown;
        question.PreviewMouseDown += OnPreviewMouseDown;

        // A page that is drawn anew shows a question that was already open: no reason to scroll to it.
        var isNewStep = question.IsLoaded;

        // After the layout.
        question.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            Place(question, isNewStep);
            InPlaceSince.TryAdd(step, Environment.TickCount);
        });
    }

    private static void Place(Border question, bool isNewStep)
    {
        if (!question.IsVisible || question.Child is not TextAndActionsPanel { Children: [_, Panel actions] })
        {
            return;
        }

        // Not left to the focus: a button that already has it does not scroll when the question grows above it.
        if (isNewStep)
        {
            question.BringIntoView();
            question.UpdateLayout();

            // In a window lower than the question, its buttons.
            actions.BringIntoView();
            question.UpdateLayout();
        }
    }

    // A button that got no press does nothing on the release. By the time of the press itself, which may have waited for a busy app.
    private static void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (GetStrip((DependencyObject)sender) is { IsClosing: false } step
            && !(InPlaceSince.TryGetValue(step, out var since) && e.Timestamp - (int)since >= SettleMilliseconds))
        {
            e.Handled = true;
        }
    }
}
