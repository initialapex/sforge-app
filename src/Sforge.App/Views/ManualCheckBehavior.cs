using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.ViewModels;
using Sforge.App.Views.Markdown;

namespace Sforge.App.Views;

/// <summary>
/// The focus, keys and layout of the manual check cards (card-design decision). Attached properties, because the templates
/// of ManualCheckCards.xaml belong to no page.
/// </summary>
public static class ManualCheckBehavior
{
    /// <summary>How long a button that has just appeared takes no click, Enter or Space.</summary>
    private static readonly TimeSpan ArmingTime = TimeSpan.FromSeconds(0.5);

    /// <summary>The state of the card, set on its container: a change moves the focus only when it was in the card.</summary>
    public static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
        "State", typeof(ManualCheckState?), typeof(ManualCheckBehavior), new PropertyMetadata(null, OnStateChanged));

    /// <summary>What says which buttons the line of the program has, set on its container: a change moves the focus only when its button went with it.</summary>
    public static readonly DependencyProperty ProgramButtonsProperty = DependencyProperty.RegisterAttached(
        "ProgramButtons", typeof(object), typeof(ManualCheckBehavior), new PropertyMetadata(null, OnProgramButtonsChanged));

    /// <summary>The text of a box that grows: it shows the end, until the developer scrolls up in it.</summary>
    public static readonly DependencyProperty GrowingTextProperty = DependencyProperty.RegisterAttached(
        "GrowingText", typeof(string), typeof(ManualCheckBehavior), new PropertyMetadata(null, OnGrowingTextChanged));

    private static readonly DependencyProperty KeepsEndProperty = DependencyProperty.RegisterAttached(
        "KeepsEnd", typeof(bool), typeof(ManualCheckBehavior), new PropertyMetadata(false));

    /// <summary>The own width below which the two step columns stack.</summary>
    public static readonly DependencyProperty StackBelowProperty = DependencyProperty.RegisterAttached(
        "StackBelow", typeof(double), typeof(ManualCheckBehavior), new PropertyMetadata(0d, OnStackBelowChanged));

    /// <summary>True below an element that is narrower than its <see cref="StackBelowProperty"/> (inherited).</summary>
    public static readonly DependencyProperty IsStackedProperty = DependencyProperty.RegisterAttached(
        "IsStacked", typeof(bool), typeof(ManualCheckBehavior), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>True on a button that waits <see cref="ArmingTime"/> each time it appears.</summary>
    public static readonly DependencyProperty ArmsProperty = DependencyProperty.RegisterAttached(
        "Arms", typeof(bool), typeof(ManualCheckBehavior), new PropertyMetadata(false, OnArmsChanged));

    /// <summary>True while the button waits: it is pale.</summary>
    public static readonly DependencyProperty IsArmingProperty = DependencyProperty.RegisterAttached(
        "IsArming", typeof(bool), typeof(ManualCheckBehavior), new PropertyMetadata(false));

    /// <summary>A text that a screen reader reads when it changes, without taking the focus.</summary>
    public static readonly DependencyProperty AnnouncesProperty = DependencyProperty.RegisterAttached(
        "Announces", typeof(string), typeof(ManualCheckBehavior), new PropertyMetadata(null, OnAnnouncesChanged));

    /// <summary>A text of the req file on a TextBlock: its markdown is rendered, and UI Automation reads its words.</summary>
    public static readonly DependencyProperty MarkdownProperty = DependencyProperty.RegisterAttached(
        "Markdown", typeof(string), typeof(ManualCheckBehavior), new PropertyMetadata(null, OnMarkdownChanged));

    public static ManualCheckState? GetState(DependencyObject element) => (ManualCheckState?)Checked(element).GetValue(StateProperty);

    public static void SetState(DependencyObject element, ManualCheckState? value) => Checked(element).SetValue(StateProperty, value);

    public static object? GetProgramButtons(DependencyObject element) => Checked(element).GetValue(ProgramButtonsProperty);

    public static void SetProgramButtons(DependencyObject element, object? value) => Checked(element).SetValue(ProgramButtonsProperty, value);

    public static string? GetGrowingText(DependencyObject element) => (string?)Checked(element).GetValue(GrowingTextProperty);

    public static void SetGrowingText(DependencyObject element, string? value) => Checked(element).SetValue(GrowingTextProperty, value);

    public static double GetStackBelow(DependencyObject element) => (double)Checked(element).GetValue(StackBelowProperty);

    public static void SetStackBelow(DependencyObject element, double value) => Checked(element).SetValue(StackBelowProperty, value);

    public static bool GetIsStacked(DependencyObject element) => (bool)Checked(element).GetValue(IsStackedProperty);

    public static void SetIsStacked(DependencyObject element, bool value) => Checked(element).SetValue(IsStackedProperty, value);

    public static bool GetArms(DependencyObject element) => (bool)Checked(element).GetValue(ArmsProperty);

    public static void SetArms(DependencyObject element, bool value) => Checked(element).SetValue(ArmsProperty, value);

    public static bool GetIsArming(DependencyObject element) => (bool)Checked(element).GetValue(IsArmingProperty);

    public static void SetIsArming(DependencyObject element, bool value) => Checked(element).SetValue(IsArmingProperty, value);

    public static string? GetAnnounces(DependencyObject element) => (string?)Checked(element).GetValue(AnnouncesProperty);

    public static void SetAnnounces(DependencyObject element, string? value) => Checked(element).SetValue(AnnouncesProperty, value);

    public static string? GetMarkdown(DependencyObject element) => (string?)Checked(element).GetValue(MarkdownProperty);

    public static void SetMarkdown(DependencyObject element, string? value) => Checked(element).SetValue(MarkdownProperty, value);

    private static DependencyObject Checked(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element;
    }

    // The state is the first property a card raises: the control that has the focus is still there.
    private static void OnStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Control card)
        {
            return;
        }

        if (e.OldValue is null)
        {
            card.PreviewKeyDown -= OnCardKey;
            card.PreviewKeyDown += OnCardKey;
            return;
        }

        if (e.NewValue is ManualCheckState now && card.IsKeyboardFocusWithin)
        {
            var before = (ManualCheckState)e.OldValue;
            var focused = Keyboard.FocusedElement as UIElement;
            // After layout: a control that has just become visible cannot take the focus yet.
            card.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => MoveFocus(card, before, now, focused));
        }
    }

    private static void MoveFocus(Control card, ManualCheckState before, ManualCheckState now, UIElement? focused)
    {
        var name = (before, now) switch
        {
            (_, ManualCheckState.PassPending) => "UndoButton",
            (_, ManualCheckState.WritingFailure) => "SeenBox",
            (ManualCheckState.WritingFailure, ManualCheckState.Waiting or ManualCheckState.Rejudging) => "FailButton",
            (ManualCheckState.PassPending or ManualCheckState.RecordFailed, ManualCheckState.Waiting or ManualCheckState.Rejudging) => "PassButton",
            (_, ManualCheckState.Rejudging) => "KeepButton",
            (ManualCheckState.Rejudging or ManualCheckState.PassPending, ManualCheckState.Passed or ManualCheckState.Failed) => "RejudgeButton",
            _ => null,
        };
        if (name is not null && Descendant(card, name) is { IsVisible: true } target)
        {
            target.Focus();
        }
        else if (focused is { IsVisible: false } && card.IsVisible)
        {
            // The control is gone: the card takes the focus where it is, without a scroll.
            card.RequestBringIntoView += StayHere;
            card.Focus();
            card.RequestBringIntoView -= StayHere;
        }
    }

    private static void StayHere(object sender, RequestBringIntoViewEventArgs e) => e.Handled = true;

    private static void OnCardKey(object sender, KeyEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ManualCheckCardViewModel card)
        {
            return;
        }

        var command = (e.Key, Keyboard.Modifiers, card.State) switch
        {
            (Key.Enter, ModifierKeys.Control, ManualCheckState.WritingFailure) => (ICommand)card.SendFailCommand,
            (Key.Escape, ModifierKeys.None, ManualCheckState.WritingFailure) => card.CancelFailCommand,
            (Key.Escape, ModifierKeys.None, ManualCheckState.RecordFailed) => card.CloseErrorCommand,
            (Key.Escape, ModifierKeys.None, ManualCheckState.Rejudging) => card.CancelRejudgeCommand,
            _ => null,
        };
        if (command is not null)
        {
            e.Handled = true;
            if (command.CanExecute(null))
            {
                command.Execute(null);
            }
        }
    }

    // The buttons are the first property the line raises, as the state is with a card.
    private static void OnProgramButtonsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is UIElement line && FocusedIn(line) is { } focused)
        {
            line.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                if (focused.IsVisible)
                {
                    return;
                }

                if (Window.GetWindow(line) is { IsActive: false } window)
                {
                    FocusWhenBack(window, line);
                }
                else
                {
                    LastButton(line)?.Focus();
                }
            });
        }
    }

    // Focus() now could take the focus from the window in front. Back in the app, WPF finds the button gone and leaves the focus
    // on the window.
    private static void FocusWhenBack(Window window, UIElement line)
    {
        window.Activated += OnBack;

        void OnBack(object? sender, EventArgs e)
        {
            window.Activated -= OnBack;
            line.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (TitleFocus.HasFallenFrom(line))
                {
                    LastButton(line)?.Focus();
                }
            });
        }
    }

    // The program opens in front of the app: the keyboard focus is gone then, and only the window knows where it was.
    private static UIElement? FocusedIn(UIElement line)
    {
        var focused = Window.GetWindow(line) is { IsActive: false } window ? FocusManager.GetFocusedElement(window) : Keyboard.FocusedElement;
        return focused is UIElement element && line.IsAncestorOf(element) ? element : null;
    }

    private static Button? LastButton(DependencyObject root) =>
        root is ActionsWrapPanel actions
            ? actions.Children.OfType<Button>().LastOrDefault(b => b.IsVisible)
            : Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root)).Select(i => LastButton(VisualTreeHelper.GetChild(root, i))).FirstOrDefault(b => b is not null);

    private static void OnGrowingTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box)
        {
            return;
        }

        KeepEndOf(box);
        var text = e.NewValue as string ?? string.Empty;
        if (e.OldValue is string { Length: > 0 } old && text.StartsWith(old, StringComparison.Ordinal))
        {
            // A new Text would put the caret at the start, and a box with the focus scrolls to its caret.
            box.AppendText(text[old.Length..]);
            return;
        }

        var wasAtEnd = IsAtEnd(box);
        box.Text = text;
        if (wasAtEnd)
        {
            box.CaretIndex = text.Length;
        }
    }

    private static bool IsAtEnd(TextBox box) => box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight - 1;

    private static void KeepEndOf(TextBox box)
    {
        if (box.GetValue(KeepsEndProperty) is false)
        {
            box.SetValue(KeepsEndProperty, true);

            // The offsets are still those before the change. A narrower box wraps more lines.
            box.TextChanged += (_, _) => KeepEnd();
            box.SizeChanged += (_, _) => KeepEnd();
            box.IsVisibleChanged += (_, _) => box.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, box.ScrollToEnd);

            void KeepEnd()
            {
                if (IsAtEnd(box))
                {
                    box.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, box.ScrollToEnd);
                }
            }
        }
    }

    private static void OnStackBelowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element)
        {
            element.SizeChanged -= OnSizeChanged;
            element.SizeChanged += OnSizeChanged;
        }
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        SetIsStacked(element, e.NewSize.Width < GetStackBelow(element));
    }

    private static void OnArmsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Button button && e.NewValue is true)
        {
            button.IsVisibleChanged += OnButtonShown;
            button.PreviewMouseLeftButtonDown += OnButtonPressed;
            button.PreviewKeyDown += OnButtonKey;
        }
    }

    private static void OnButtonShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true)
        {
            return;
        }

        var button = (Button)sender;
        SetIsArming(button, true);
        var timer = new DispatcherTimer(DispatcherPriority.Input, button.Dispatcher) { Interval = ArmingTime };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            SetIsArming(button, false);
        };
        timer.Start();
    }

    private static void OnButtonPressed(object sender, MouseButtonEventArgs e) => e.Handled |= GetIsArming((Button)sender);

    // A key that is still held from the button before is not a press of this one.
    private static void OnButtonKey(object sender, KeyEventArgs e) =>
        e.Handled |= e.Key is Key.Enter or Key.Space && (e.IsRepeat || GetIsArming((Button)sender));

    private static void OnAnnouncesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement { IsLoaded: true } element && !string.IsNullOrEmpty(e.NewValue as string)
            && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            // After layout, so the text is there when the reader asks for it. One that a newer text has replaced by then is not
            // raised: the reader would read the newer one twice.
            element.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (element.IsVisible && Equals(GetAnnounces(element), e.NewValue))
                {
                    UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                }
            });
        }
    }

    // The Text of a TextBlock with inlines is empty, and its accessible name with it: words without markdown stay plain text.
    private static void OnMarkdownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block)
        {
            return;
        }

        var text = e.NewValue as string ?? string.Empty;
        var words = MarkdownRenderer.PlainText(text);
        AutomationProperties.SetName(block, words);
        MarkdownText.SetText(block, words == text ? null : text);
        if (words == text)
        {
            block.Text = text;
        }
    }

    private static FrameworkElement? Descendant(DependencyObject root, string name)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child is FrameworkElement element && element.Name == name ? element : Descendant(child, name)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
