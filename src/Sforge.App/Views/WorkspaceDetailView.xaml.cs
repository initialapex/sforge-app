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

    // What had the focus last in a waiting card.
    private IInputElement? _cardFocus;

    // True while a close runs that was confirmed with the keyboard focus in the question.
    private bool _questionHadFocus;

    // The margin of the page without the room of KeepPlace.
    private readonly Thickness _pageMargin;

    // What the last layout showed: a header that changes its height together with it does not do so by itself.
    private object? _shown;

    // The card that counted down then.
    private QuestionItemViewModel? _counting;

    // Where the page was before KeepPlace scrolled it, while it does; where that scroll goes until it is laid out; whether the
    // developer has scrolled since; and the empty room that it needed before and after the page's content.
    private double? _home;
    private double? _target;
    private bool _hasScrolled;
    private double _roomAbove;
    private double _roomBelow;

    public WorkspaceDetailView()
    {
        InitializeComponent();
        _pageMargin = ScrolledContent.Margin;
        DataContextChanged += OnDataContextChanged;
        LayoutUpdated += OnLaidOut;
        PreviewMouseMove += OnInputMoved;
        PreviewMouseLeftButtonUp += OnInputMoved;
        MouseLeave += OnInputMoved;
        LostKeyboardFocus += OnInputMoved;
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

    // A click on the last output selects text or does nothing; the banner behind it would open the conversation.
    private void OnFailureMouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

    // The end of the output is what was written last.
    private void OnFailureOutputShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is TextBox output)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, output.ScrollToEnd);
        }
    }

    // 到卡片 (workshop-answer-design): once 概要 is laid out, the card scrolls into view, its border flashes once, and the
    // focus goes to its first option, or to where reading a permission card starts (PermissionFocus).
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
        var controls = Descendants(card).OfType<Control>().Where(c => c.IsVisible).ToList();
        var target = card.DataContext is PermissionItemViewModel prompt
            ? PermissionFocus(prompt).Select(name => controls.Find(c => AutomationProperties.GetAutomationId(c) == $"DetailPermission{name}-{requestId}")).FirstOrDefault(c => c is not null)
            : controls.Find(c => c is ToggleButton && DecisionKeys.GetIsOption(c));
        target?.Focus();
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => ShowTop(card));
    }

    // Enter must not answer a prompt right after the jump: the content of a tool guard did not check, otherwise 拒絕…, or the
    // open reason box. A refused card has 關閉 only.
    private static string[] PermissionFocus(PermissionItemViewModel prompt) =>
        prompt.IsRefused ? ["Close"] : prompt.IsDenying ? ["DenyReason"] : prompt.IsUnchecked ? ["Command", "Fields"] : ["Deny"];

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

    // The banner changes its height by itself: a question arrives, or a long answer counts down. While a waiting card is in
    // use the page scrolls by the same height, so what the pointer or the focus is on stays there (guards, layout). A resized
    // window, another tab, another workspace and the arrival of its details lay out the page anew: there is no place to keep.
    // Before Loaded the bindings settle.
    private void OnHeaderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsLoaded && e.HeightChanged && Equals(Shown(), _shown) && (WaitingCards.AreInUse || IsCountdownShown()))
        {
            KeepPlace(e.NewSize.Height - e.PreviousSize.Height);
        }
    }

    // The card that was picked, also on another screen, keeps its place from the start of its countdown to the end of it: also
    // for the change that an undo makes, when the card counts no more. A card that was sent has no place.
    private bool IsCountdownShown() => Counting() is not null || (_counting is not null && Cards().Contains(_counting));

    private QuestionItemViewModel? Counting() => Cards().OfType<QuestionItemViewModel>().FirstOrDefault(c => c.Countdown is not null);

    private IEnumerable<object> Cards() => DataContext is WorkspaceDetailViewModel { SelectedTab: DetailTab.Summary } page ? page.ShownCards : [];

    private object? Shown() =>
        DataContext is WorkspaceDetailViewModel page ? (RenderSize, page, page.WorkspaceId, page.SelectedTab, page.IsLoading, page.Sketch?.IsFocusMode) : null;

    // Every layout ends here, and with it a countdown, a card that has gone, a resized window and another tab.
    private void OnLaidOut(object? sender, EventArgs e)
    {
        var shown = Shown();
        if (!Equals(shown, _shown))
        {
            FreePlace();
        }

        (_shown, _counting) = (shown, Counting());
        FreePlaceWhenUnused();
    }

    // Scrolls the page by the height that the header took. Where the page cannot scroll that far, it gets empty room at its
    // end or its start. The heights are those of the layout that runs: the scroller's own numbers are still the old ones.
    private void KeepPlace(double height)
    {
        var offset = _target ?? Scroller.VerticalOffset;
        _home ??= offset;
        var target = offset - _roomAbove + height;
        var content = ScrolledContent.DesiredSize.Height - _roomAbove - _roomBelow;
        SetRoom(Math.Max(0, -target), target > 0 ? Math.Max(0, target + Scroller.ActualHeight - content) : 0);
        _target = target + _roomAbove;
        Scroller.ScrollToVerticalOffset(_target.Value);
    }

    private void SetRoom(double above, double below)
    {
        (_roomAbove, _roomBelow) = (above, below);
        ScrolledContent.Margin = new Thickness(_pageMargin.Left, _pageMargin.Top + above, _pageMargin.Right, _pageMargin.Bottom + below);
    }

    // A press that takes the focus out of a card must not lose what it is on before the button is up.
    private void FreePlaceWhenUnused()
    {
        if (_home is not null && !WaitingCards.AreInUse && _counting is null && Mouse.LeftButton != MouseButtonState.Pressed)
        {
            FreePlace();
        }
    }

    // What the pointer and the focus are on is settled only after the event that says they left.
    private void OnInputMoved(object sender, RoutedEventArgs e)
    {
        if (_home is not null)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, FreePlaceWhenUnused);
        }
    }

    // The page goes back to where it would be without the kept place, or stays where the developer has scrolled it since.
    private void FreePlace()
    {
        if (_home is not { } home)
        {
            return;
        }

        var to = _hasScrolled ? (_target ?? Scroller.VerticalOffset) - _roomAbove : home;
        SetRoom(0, 0);
        (_home, _target, _hasScrolled) = (null, null, false);
        Scroller.ScrollToVerticalOffset(Math.Max(0, to));
    }

    private void OnPageScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Scroller))
        {
            return;
        }

        // A page that becomes shorter scrolls by itself.
        var isTheirs = e.VerticalChange != 0 && e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0
            && (_target is not { } target || Math.Abs(e.VerticalOffset - target) > 1);
        _target = null;
        if (_home is null || !isTheirs)
        {
            return;
        }

        // The room goes as soon as the developer has scrolled it out of sight, also while the card is still in use.
        _hasScrolled = true;
        if (_roomBelow > 0 && Scroller.ScrollableHeight - Scroller.VerticalOffset >= _roomBelow)
        {
            SetRoom(_roomAbove, 0);
        }

        if (_roomAbove > 0 && Scroller.VerticalOffset >= _roomAbove)
        {
            _target = Scroller.VerticalOffset - _roomAbove;
            Scroller.ScrollToVerticalOffset(_target.Value);
            SetRoom(0, _roomBelow);
        }
    }

    // In a very low window the header scrolls: 復原 must be in sight for the few seconds that it works.
    private void OnBannerUndoShown(object sender, DependencyPropertyChangedEventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (BannerUndoButton.IsVisible)
            {
                BannerUndoButton.BringIntoView();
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

    private void OnCardFocused(object sender, KeyboardFocusChangedEventArgs e) => _cardFocus = e.NewFocus;

    // A card goes with the focus in it: the answer was sent, or the question is over. WPF gives the focus to the window then;
    // the title takes it, where an Enter that is still held presses nothing. A focus that the developer took elsewhere stays.
    private void OnCardFocusLost(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false && _cardFocus is UIElement { IsVisible: false })
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (IsVisible && Keyboard.FocusedElement is Visual fallen && fallen.IsAncestorOf(this))
                {
                    TitleFocus.Move(this, null);
                }
            });
        }
    }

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
