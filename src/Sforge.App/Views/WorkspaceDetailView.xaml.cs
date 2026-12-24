using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

public partial class WorkspaceDetailView : UserControl
{
    // How long 到卡片's flash, or its still thick border without animations, stays on the card (workshop-answer-v1).
    private static readonly TimeSpan FlashTime = TimeSpan.FromSeconds(1.2);

    // Room a jump leaves above its target, so a card's border and a thread's first line show whole.
    private const double TopRoom = 24;

    // Room a jump keeps clear at the bottom of the page for the Snackbar, which lies over it.
    private const double SnackbarRoom = 72;

    // True while a close runs that was confirmed with the keyboard focus in the question.
    private bool _questionHadFocus;

    // True when an answer was counting down at the last change of the header's height.
    private bool _wasCounting;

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
            old.FocusCheckRequested -= OnFocusCheck;
            old.PropertyChanged -= OnPageChanged;
            old.Review.ScrollRequested -= OnScrollRequested;
        }

        if (e.NewValue is WorkspaceDetailViewModel page)
        {
            page.FocusCardRequested += OnFocusCard;
            page.FocusCheckRequested += OnFocusCheck;
            page.PropertyChanged += OnPageChanged;
            page.Review.ScrollRequested += OnScrollRequested;
        }
    }

    // 收尾 asks before it runs: the focus goes to 取消, also when the question takes its next step while the focus is in it,
    // and back to 收尾 when the answer was no or the close failed.
    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WorkspaceDetailViewModel.CloseStrip) || sender is not WorkspaceDetailViewModel page)
        {
            return;
        }

        // The buttons are off while the close runs, which takes the focus from them.
        var hadFocus = _questionHadFocus || CloseStrip.IsKeyboardFocusWithin;
        _questionHadFocus = hadFocus && page.CloseStrip is { IsClosing: true };
        if (page.CloseStrip is { IsClosing: false })
        {
            if (hadFocus || !CloseStrip.IsVisible)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => CloseCancelButton.Focus());
            }
        }
        else if (page.CloseStrip is null && (hadFocus || IsKeyboardFocusWithin))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => CloseButton.Focus());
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

        if (Descendants(card).OfType<Border>().FirstOrDefault() is { } frame)
        {
            Flash(frame);
        }

        // The focus first: it brings only its own control into view. Once that scroll is laid out, the card's top goes
        // to the top of the page, so its kind and question show above the focused option.
        var deny = "DetailPermissionDeny-" + requestId;
        var target = Descendants(card).OfType<Control>().FirstOrDefault(c =>
            c.IsVisible && ((c is ToggleButton && DecisionKeys.GetIsOption(c)) || (c is Button && AutomationProperties.GetAutomationId(c) == deny)));
        target?.Focus();
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => ShowTop(card));
    }

    // 開始驗收 (start-button decision): the card itself takes the focus, not 通過, so another Enter judges nothing. It
    // flashes, because it may have the focus already.
    private void OnFocusCheck(object? sender, ManualCheckCardViewModel? card) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusCheck(card is null ? "ChecksHandoff" : "Check-" + card.Id));

    private void FocusCheck(string automationId)
    {
        if (Descendants(ManualChecksArea).OfType<GroupBox>().FirstOrDefault(g => g.IsVisible && AutomationProperties.GetAutomationId(g) == automationId) is not { } target)
        {
            return;
        }

        if (Descendants(target).OfType<Border>().FirstOrDefault() is { } frame)
        {
            Flash(frame);
        }

        target.Focus();
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => ShowTop(target));
    }

    // 到規格, 下一個要確認, a source link or 也在 待決定 › of the 規格 tab: once the tab is laid out, the element of that
    // AutomationId (a line, a thread, an Open card) scrolls into view and flashes once.
    private void OnScrollRequested(object? sender, string automationId) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ScrollTo(automationId));

    private void ScrollTo(string automationId)
    {
        // A view that left the page must not take the jump of the one that replaced it.
        if (!IsVisible || DataContext is not WorkspaceDetailViewModel)
        {
            return;
        }

        if (Descendants(Scroller).OfType<FrameworkElement>().FirstOrDefault(e =>
                e.IsVisible && AutomationProperties.GetAutomationId(e) == automationId) is not { } target)
        {
            return;
        }

        if (Descendants(target).OfType<Border>().FirstOrDefault() is { } frame)
        {
            Flash(frame);
        }

        ShowTop(target, always: true);
    }

    // Scrolls the card's top to TopRoom below the top of the page: always for a jump of the 規格 tab (spec-review-layout),
    // else only when part of the card is out of view or within SnackbarRoom of the bottom. A card taller than the page
    // shows its top first.
    private void ShowTop(FrameworkElement card, bool always = false)
    {
        if (!card.IsVisible || !Scroller.IsAncestorOf(card))
        {
            return;
        }

        Scroller.UpdateLayout();
        var top = card.TransformToAncestor(Scroller).Transform(new Point(0, 0)).Y;
        if (always || top < TopRoom || top + card.ActualHeight > Scroller.ViewportHeight - SnackbarRoom)
        {
            Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset + top - TopRoom);
        }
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

    // The banner grows when it has to say a long answer: the page scrolls by the same height, so the option under the
    // pointer stays there (layout), and back once the countdown is over. What the page cannot scroll, a short one, it is
    // drawn higher.
    private void OnHeaderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var isCounting = DataContext is WorkspaceDetailViewModel { Banner.Countdown: not null };
        if (isCounting || _wasCounting)
        {
            var raised = ScrolledContent.RenderTransform is TranslateTransform { Y: var y } ? -y : 0;
            var target = Scroller.VerticalOffset + raised + e.NewSize.Height - e.PreviousSize.Height;
            Scroller.ScrollToVerticalOffset(target);
            ScrolledContent.RenderTransform = isCounting && target > Scroller.ScrollableHeight
                ? new TranslateTransform(0, Scroller.ScrollableHeight - target)
                : Transform.Identity;
        }

        _wasCounting = isCounting;
    }

    // In a very low window the header scrolls: 復原 must be in sight for the few seconds that it works. After them the page is
    // not drawn higher any more, also when the next banner is as high as this one.
    private void OnBannerUndoShown(object sender, DependencyPropertyChangedEventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (BannerUndoButton.IsVisible)
            {
                BannerUndoButton.BringIntoView();
            }
            else
            {
                ScrolledContent.RenderTransform = Transform.Identity;
            }
        });

    // 復原 of the banner is gone after its press: the option it took back takes the focus when 概要 shows it, else the button
    // that comes in its place.
    private void OnBannerUndo(object sender, RoutedEventArgs e)
    {
        if (DecisionKeys.Options(AgentCardList).Any(o => o.IsChecked == true))
        {
            DecisionKeys.ReturnFocus(AgentCardList);
        }
        else
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => BannerActionButton.Focus());
        }
    }

    // A click in a strip of the banner is about the strip: it must not run the banner's button.
    private void OnBannerStripMouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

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
