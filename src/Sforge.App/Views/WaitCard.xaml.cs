using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.Core.Permissions;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>
/// The card of what waits in the place of the status banner, its line on the other tabs, and what ended above them. Where
/// the focus goes is the focus-map decision: what comes or changes by itself never takes it.
/// </summary>
public partial class WaitCard : UserControl
{
    // What had the focus last in here, and the request that it answered; null for an ended card.
    private IInputElement? _focused;
    private string? _answered;

    public WaitCard()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        GotKeyboardFocus += OnFocused;
        IsKeyboardFocusWithinChanged += OnFocusLost;
    }

    /// <summary>The card went with the focus in it and nothing else waits; the argument is the request that it showed, null for an ended card.</summary>
    internal event Action<string?>? FocusLeft;

    private WaitCardViewModel? Model => DataContext as WaitCardViewModel;

    /// <summary>The height that the card wants within its limit; 0 while it does not show.</summary>
    internal double CardHeight => CardBox.DesiredSize.Height;

    /// <summary>Limits the height of the card.</summary>
    /// <returns>True when the limit changed: what is around the card has to be measured again.</returns>
    internal bool Limit(double height)
    {
        if (Math.Abs(CardBox.MaxHeight - height) < 0.5)
        {
            return false;
        }

        CardBox.MaxHeight = height;
        return true;
    }

    /// <summary>The element whose height <see cref="Limit"/> changes.</summary>
    internal UIElement Limited => CardBox;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is WaitCardViewModel old)
        {
            old.FocusRequested -= OnFocusRequested;
        }

        if (e.NewValue is WaitCardViewModel card)
        {
            card.FocusRequested += OnFocusRequested;
        }
    }

    private void OnFocusRequested(object? sender, EventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, FocusStart);

    // The picked option, else the first one; 開啟 PR of a PR card; 拒絕… of a permission, so another Enter allows nothing; the title of a Merge.
    private void FocusStart()
    {
        if (!Card.IsVisible || Model?.Item is not { } item)
        {
            return;
        }

        var start = item switch
        {
            PermissionItemViewModel { IsDenying: true } deny => Find("DetailPermissionDenyReason-" + deny.RequestId),
            PermissionItemViewModel prompt => Find("DetailPermissionDeny-" + prompt.RequestId),
            QuestionItemViewModel { PrCard.Kind: PrCardKind.LocalMerge } => null,
            QuestionItemViewModel { OpenPrText: not null } pr => Find("DetailQuestionOpenPrButton-" + pr.RequestId),
            _ => DecisionKeys.Options(ItemHolder).FirstOrDefault(o => o.IsChecked == true) ?? DecisionKeys.Options(ItemHolder).FirstOrDefault(),
        };
        if (start is null)
        {
            TitleFocus.Move(Card, item.Matter);
        }
        else
        {
            start.Focus();
        }
    }

    private void OnFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        _focused = e.NewFocus;
        _answered = EndedCards.IsKeyboardFocusWithin ? null : Model?.Item is AgentCardViewModel prompt ? prompt.RequestId : OpenAnswersViewModel.ReceiptId;
    }

    // The card goes with the focus in it: the answer was sent, or the question is over. WPF gives the focus to the window
    // then. A focus that the developer took elsewhere stays.
    private void OnFocusLost(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false)
        {
            KeepFocus(_focused);
        }
    }

    /// <summary>Moves the focus on when <paramref name="last"/> had it in here and has gone.</summary>
    internal void KeepFocus(IInputElement? last)
    {
        if (last is UIElement { IsVisible: false } && ReferenceEquals(last, _focused))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (IsLoaded && TitleFocus.HasFallenFrom(this))
                {
                    MoveOn();
                }
            });
        }
    }

    // On a title an Enter that is still held presses nothing.
    private void MoveOn()
    {
        if (TakeFocus())
        {
            return;
        }

        if (_answered is { } request && Find("DetailPermissionClose-" + request) is { } close)
        {
            // The answer came too late: the card stays above with 關閉 only.
            close.Focus();
        }
        else
        {
            FocusLeft?.Invoke(_answered);
        }
    }

    /// <summary>
    /// The focus goes to the title of the card, or to its line on another tab: for what had the focus and has gone. Neither
    /// answers anything on Enter.
    /// </summary>
    /// <returns>False when nothing waits.</returns>
    internal bool TakeFocus()
    {
        if (Model is not { Item: { } item } card)
        {
            return false;
        }

        if (card.IsCardShown)
        {
            TitleFocus.Move(Card, item.Matter);
        }
        else
        {
            Line.Focus();
        }

        return true;
    }

    // One step back at a time (keys-merged): the countdown, then the card that is open on another tab.
    private void OnCardKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.KeyboardDevice.Modifiers != ModifierKeys.None || Model is not { } card)
        {
            return;
        }

        if (card.Countdown is { IsRunning: true } countdown)
        {
            countdown.UndoCommand.Execute(null);
        }
        else if (card.IsOpened)
        {
            card.CollapseCommand.Execute(null);
            FocusLine();
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    private void OnCollapsed(object sender, RoutedEventArgs e) => FocusLine();

    // 復原 of the line is gone after its press.
    private void OnUndo(object sender, RoutedEventArgs e) => FocusLine();

    private void FocusLine() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Line.Focus());

    // The Open entries are sent together, so their cards leave these keys to what is around them: Ctrl+Enter, and Enter in 其他.
    private void OnOpenAnswersKey(object sender, KeyEventArgs e)
    {
        var isSend = e.Key == Key.Enter && e.KeyboardDevice.Modifiers switch
        {
            ModifierKeys.Control => true,
            ModifierKeys.None => e.OriginalSource is TextBox,
            _ => false,
        };
        if (isSend && !ArrivalGuard.StopEarly(e.OriginalSource, e) && sender is FrameworkElement { DataContext: OpenAnswersViewModel open })
        {
            e.Handled = true;
            if (open.SendCommand.CanExecute(null))
            {
                open.SendCommand.Execute(null);
            }
        }
    }

    private Control? Find(string automationId) =>
        Descendants(this).OfType<Control>().FirstOrDefault(c => c.IsVisible && AutomationProperties.GetAutomationId(c) == automationId);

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
}
