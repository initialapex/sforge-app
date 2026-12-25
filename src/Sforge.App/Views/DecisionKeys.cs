using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// The keys of the decision cards (keyboard decision): Up and Down move the focus between the options without a pick, Enter
/// picks as Space does, Esc undoes a countdown, and Ctrl+Enter sends now. Attached properties, because the templates belong
/// to no page.
/// </summary>
public static class DecisionKeys
{
    /// <summary>True on a card, whose keys these are.</summary>
    public static readonly DependencyProperty IsCardProperty = DependencyProperty.RegisterAttached(
        "IsCard", typeof(bool), typeof(DecisionKeys), new PropertyMetadata(false, OnIsCardChanged));

    /// <summary>True on what holds the options of one question: Up and Down stay in it.</summary>
    public static readonly DependencyProperty IsQuestionProperty = DependencyProperty.RegisterAttached(
        "IsQuestion", typeof(bool), typeof(DecisionKeys), new PropertyMetadata(false));

    /// <summary>True on an option and on 其他, not on the toggles that unfold something.</summary>
    public static readonly DependencyProperty IsOptionProperty = DependencyProperty.RegisterAttached(
        "IsOption", typeof(bool), typeof(DecisionKeys), new PropertyMetadata(false, OnIsOptionChanged));

    /// <summary>True on a control that takes the focus when it appears on a pick made in its card.</summary>
    public static readonly DependencyProperty TakesFocusProperty = DependencyProperty.RegisterAttached(
        "TakesFocus", typeof(bool), typeof(DecisionKeys), new PropertyMetadata(false, OnTakesFocusChanged));

    /// <summary>True on a button that is gone after its press, such as 復原: the picked option takes the focus.</summary>
    public static readonly DependencyProperty ReturnsFocusProperty = DependencyProperty.RegisterAttached(
        "ReturnsFocus", typeof(bool), typeof(DecisionKeys), new PropertyMetadata(false, OnReturnsFocusChanged));

    public static bool GetIsCard(DependencyObject element) => (bool)Checked(element).GetValue(IsCardProperty);

    public static void SetIsCard(DependencyObject element, bool value) => Checked(element).SetValue(IsCardProperty, value);

    public static bool GetIsQuestion(DependencyObject element) => (bool)Checked(element).GetValue(IsQuestionProperty);

    public static void SetIsQuestion(DependencyObject element, bool value) => Checked(element).SetValue(IsQuestionProperty, value);

    public static bool GetIsOption(DependencyObject element) => (bool)Checked(element).GetValue(IsOptionProperty);

    public static void SetIsOption(DependencyObject element, bool value) => Checked(element).SetValue(IsOptionProperty, value);

    public static bool GetTakesFocus(DependencyObject element) => (bool)Checked(element).GetValue(TakesFocusProperty);

    public static void SetTakesFocus(DependencyObject element, bool value) => Checked(element).SetValue(TakesFocusProperty, value);

    public static bool GetReturnsFocus(DependencyObject element) => (bool)Checked(element).GetValue(ReturnsFocusProperty);

    public static void SetReturnsFocus(DependencyObject element, bool value) => Checked(element).SetValue(ReturnsFocusProperty, value);

    /// <summary>The options below <paramref name="root"/> that can take the focus, from top to bottom.</summary>
    internal static IEnumerable<ToggleButton> Options(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ToggleButton option && GetIsOption(option))
            {
                if (option.IsVisible)
                {
                    yield return option;
                }

                continue;
            }

            foreach (var below in Options(child))
            {
                yield return below;
            }
        }
    }

    /// <summary>
    /// The option picked below <paramref name="root"/> takes the focus once what the caller does now has been laid out, if
    /// the control that had it is gone; with <paramref name="always"/> also when it is not. 復原 takes the pick back, so the
    /// option is looked up now. After the press of a button the page stays where it is (layout); after a key, which is
    /// <paramref name="always"/>, the option comes into sight.
    /// </summary>
    internal static void ReturnFocus(FrameworkElement root, bool always = false)
    {
        if (Options(root).FirstOrDefault(o => o.IsChecked == true) is not { } picked)
        {
            return;
        }

        var pressed = Keyboard.FocusedElement;
        root.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            var isGone = pressed is not UIElement { IsVisible: true };
            if (picked.IsVisible && (isGone || (always && ReferenceEquals(Keyboard.FocusedElement, pressed))))
            {
                if (always)
                {
                    picked.Focus();
                }
                else
                {
                    FocusInPlace(picked);
                }
            }
        });
    }

    private static DependencyObject Checked(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element;
    }

    private static void OnIsCardChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement card)
        {
            card.PreviewKeyDown -= OnKey;
            if (e.NewValue is true)
            {
                card.PreviewKeyDown += OnKey;
            }
        }
    }

    private static void OnIsOptionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ToggleButton option)
        {
            option.PreviewMouseLeftButtonDown -= OnOptionPressed;
            if (e.NewValue is true)
            {
                option.PreviewMouseLeftButtonDown += OnOptionPressed;
            }
        }
    }

    // The press gives the option the focus, and the focus scrolls one that is partly out of sight: under the pointer it has
    // to stay where it is. It takes the focus here first, without the scroll.
    private static void OnOptionPressed(object sender, MouseButtonEventArgs e) => FocusInPlace((ToggleButton)sender);

    private static void FocusInPlace(ToggleButton option)
    {
        option.RequestBringIntoView += StayHere;
        option.Focus();
        option.RequestBringIntoView -= StayHere;
    }

    private static void StayHere(object sender, RequestBringIntoViewEventArgs e) => e.Handled = true;

    // While an input method composes, the key is ImeProcessed, so its Enter does not come here.
    private static void OnKey(object sender, KeyEventArgs e)
    {
        // Enter picks, and sends from 其他 and with Ctrl; Esc only takes back.
        if (e.Key == Key.Enter && ArrivalGuard.StopEarly(e.OriginalSource, e))
        {
            return;
        }

        var card = (FrameworkElement)sender;
        var item = card.DataContext as QuestionItemViewModel;
        var option = e.OriginalSource as ToggleButton is { } toggle && GetIsOption(toggle) ? toggle : null;
        switch (e.Key, e.KeyboardDevice.Modifiers)
        {
            // The Enter that picked a Merge is still held when its confirmation takes the focus.
            case (Key.Enter, _) when e.IsRepeat && item is not null:
                break;
            case (Key.Up or Key.Down, ModifierKeys.None) when option is not null:
                Move(option, e.Key == Key.Down ? 1 : -1);
                break;
            case (Key.Enter, ModifierKeys.None) when option is not null:
                // As Space: a radio button stays checked, a check box toggles.
                option.SetCurrentValue(ToggleButton.IsCheckedProperty, option is RadioButton || option.IsChecked != true);
                break;
            case (Key.Enter, ModifierKeys.None) when item is not null && e.OriginalSource is TextBox:
                Send(item);
                break;
            case (Key.Enter, ModifierKeys.Control) when item is not null:
                ReturnFocus(card);
                Send(item);
                break;
            case (Key.Escape, ModifierKeys.None) when item?.Countdown is { } countdown:
                ReturnFocus(card, always: true);
                countdown.UndoCommand.Execute(null);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private static void Send(QuestionItemViewModel item)
    {
        if (item.Countdown is { } countdown)
        {
            countdown.SendNowCommand.Execute(null);
        }
        else if (item.ShowsSend && item.SendCommand.CanExecute(null))
        {
            item.SendCommand.Execute(null);
        }
    }

    private static void Move(ToggleButton option, int step)
    {
        if (Above(option, GetIsQuestion) is { } question)
        {
            var options = Options(question).ToList();
            options[(options.IndexOf(option) + step + options.Count) % options.Count].Focus();
        }
    }

    private static void OnTakesFocusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element && e.NewValue is true)
        {
            element.IsVisibleChanged += OnShown;
        }
    }

    // The picks are shared (drafts-in-hub): one made in the chat panel shows the control here too and must leave the focus
    // where the developer types.
    private static void OnShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement element)
        {
            // After layout: a control that has just become visible cannot take the focus yet, nor has it its place in the card.
            element.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (Above(element, GetIsCard) is UIElement { IsKeyboardFocusWithin: true })
                {
                    element.Focus();
                }
            });
        }
    }

    private static void OnReturnsFocusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ButtonBase button && e.NewValue is true)
        {
            // The click comes before the command.
            button.Click += (_, _) =>
            {
                if (Above(button, GetIsCard) is FrameworkElement card)
                {
                    ReturnFocus(card);
                }
            };
        }
    }

    private static DependencyObject? Above(DependencyObject element, Func<DependencyObject, bool> isIt)
    {
        var at = VisualTreeHelper.GetParent(element);
        while (at is not null && !isIt(at))
        {
            at = VisualTreeHelper.GetParent(at);
        }

        return at;
    }
}
