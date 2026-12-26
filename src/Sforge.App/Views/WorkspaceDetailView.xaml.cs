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
    // How long the flash of a jump, or its still thick border without animations, stays on the card (workshop-answer-v1).
    private static readonly TimeSpan FlashTime = TimeSpan.FromSeconds(1.2);

    // Room a jump leaves above its target, so a card's border and a thread's first line show whole.
    private const double TopRoom = 24;

    // Room a jump keeps clear at the bottom of the page for the Snackbar, which lies over it.
    private const double SnackbarRoom = 72;

    // What has, or had last, the keyboard focus in the banner.
    private IInputElement? _focusedInBanner;

    // The window of the page, and what had the focus in the page when another window took it.
    private Window? _window;
    private IInputElement? _leftOn;

    // What has, or had last, the keyboard focus in the page.
    private IInputElement? _focused;

    // True while a close runs that was confirmed with the keyboard focus in the question.
    private bool _questionHadFocus;

    // The margin of the page without the room of KeepPlace.
    private readonly Thickness _pageMargin;

    // What the last layout showed: a header that changes its height together with it does not do so by itself.
    private object? _shown;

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
        Head.Card = Waiting;
        Waiting.FocusLeft += OnWaitingLeft;
        BannerBox.GotKeyboardFocus += (_, e) => _focusedInBanner = e.NewFocus;
        BannerBox.IsKeyboardFocusWithinChanged += OnBannerFocusLost;
        LayoutUpdated += OnLaidOut;
        PreviewMouseMove += OnInputMoved;
        PreviewMouseLeftButtonUp += OnInputMoved;
        MouseLeave += OnInputMoved;
        LostKeyboardFocus += OnInputMoved;
        LostKeyboardFocus += (_, e) => _leftOn = e.NewFocus is null ? e.OldFocus : null;
        KeyDown += OnBackKey;
        GotKeyboardFocus += (_, e) => _focused = e.NewFocus;
        Loaded += (_, _) => Watch(Window.GetWindow(this));
        Unloaded += (_, _) => Watch(null);
    }

    private void Watch(Window? window)
    {
        _window?.Activated -= OnWindowActivated;
        _window?.KeyDown -= OnBackKey;
        _window = window;
        _window?.Activated += OnWindowActivated;
        _window?.KeyDown += OnBackKey;
    }

    // Alt+← goes back, wherever in the window the focus is (back-key decision). In a text box it belongs to the text, and a
    // web page does not hand it on (AppWebView). An open dialog is answered first.
    private void OnBackKey(object sender, KeyEventArgs e)
    {
        if (e is { Handled: false, Key: Key.System, SystemKey: Key.Left }
            && e.KeyboardDevice.Modifiers == ModifierKeys.Alt
            && e.OriginalSource is not (TextBoxBase or PasswordBox)
            && DataContext is WorkspaceDetailViewModel { AbandonDialog: null } page)
        {
            e.Handled = true;
            page.BackCommand.Execute(null);
        }
    }

    // Nothing else waits any more while the focus is on 下一件等你: it goes to the card of this workspace, else to the title.
    private void OnNextButtonVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false && IsVisible && ReferenceEquals(_focused, NextButton))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (IsVisible && TitleFocus.HasFallenFrom(NextButton) && !Waiting.TakeFocus())
                {
                    TitleFocus.Move(this, TitleFocus.Page);
                }
            });
        }
    }

    // The agent asks, or an answer is sent, while the developer is in another window: the element that had the focus is gone
    // when they come back.
    private void OnWindowActivated(object? sender, EventArgs e)
    {
        var left = _leftOn;
        _leftOn = null;
        if (left is not null && ReferenceEquals(left, _focusedInBanner))
        {
            KeepBannerFocus();
        }
        else
        {
            Waiting.KeepFocus(left);
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is WorkspaceDetailViewModel old)
        {
            old.FocusCheckRequested -= OnFocusCheck;
            old.PropertyChanged -= OnPageChanged;
            old.Review.ScrollRequested -= OnScrollRequested;
        }

        if (e.NewValue is WorkspaceDetailViewModel page)
        {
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

    // The header changes its height by itself: a question arrives, or was answered. While a card of the tab is in use the page scrolls by the same height, so what the pointer or the focus is on stays there (guards, layout). A resized
    // window, another tab, another workspace and the arrival of its details lay out the page anew: there is no place to keep.
    // Before Loaded the bindings settle.
    private void OnHeaderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsLoaded && e.HeightChanged && Equals(Shown(), _shown) && WaitingCards.AreInUse)
        {
            KeepPlace(e.NewSize.Height - e.PreviousSize.Height);
        }
    }

    private object? Shown() =>
        DataContext is WorkspaceDetailViewModel page ? (RenderSize, page, page.WorkspaceId, page.SelectedTab, page.IsLoading, page.Sketch?.IsFocusMode) : null;

    // Every layout ends here, and with it a card that has gone, a resized window and another tab.
    private void OnLaidOut(object? sender, EventArgs e)
    {
        var shown = Shown();
        if (!Equals(shown, _shown))
        {
            FreePlace();
        }

        _shown = shown;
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
        if (_home is not null && !WaitingCards.AreInUse && Mouse.LeftButton != MouseButtonState.Pressed)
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

    // Nothing else waits: the focus goes to the receipt of what the developer sent, else to the banner, which is no button.
    private void OnWaitingLeft(string? request) =>
        TitleFocus.Move(this, request is not null && DataContext is WorkspaceDetailViewModel { Receipt: { ByApp: false } receipt } && receipt.RequestId == request ? "receipt" : "banner");

    // A button of the banner that did its work goes with the focus on it, or is off while it works: the focus stays in the
    // banner, on its title. 收尾 moves the focus itself. When the agent asks, the whole banner goes, with the receipt or the
    // title that got the focus after the last answer: the card in its place takes the focus. One that the developer took
    // elsewhere stays.
    private void OnBannerFocusLost(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false)
        {
            KeepBannerFocus();
        }
    }

    private void KeepBannerFocus()
    {
        if (_focusedInBanner is not UIElement { IsVisible: var isVisible, IsEnabled: var isEnabled } element
            || (isVisible && isEnabled))
        {
            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!TitleFocus.HasFallenFrom(BannerBox))
            {
                return;
            }

            if (!BannerBox.IsVisible)
            {
                Waiting.TakeFocus();
            }
            else if (!CloseStrip.IsAncestorOf(element))
            {
                TitleFocus.Move(this, "banner");
            }
        });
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
