using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Sforge.App.Core.Chat;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>Where a message box stands.</summary>
public enum MessageBoxPlace
{
    /// <summary>Under a conversation, below its web page.</summary>
    Conversation,

    /// <summary>In the middle of the 對話 page, before a chat begins.</summary>
    NewChat,

    /// <summary>On the start page.</summary>
    Home,
}

/// <summary>
/// The one message box: under a conversation, in the new chat, and on the start page (shared-composer). View concerns only: what
/// was typed and what was only put there, the keys, the focus, and the popups; everything else is the ViewModel's.
/// </summary>
public sealed partial class MessageBoxView : UserControl
{
    public static readonly DependencyProperty PlaceProperty = DependencyProperty.Register(
        nameof(Place), typeof(MessageBoxPlace), typeof(MessageBoxView), new PropertyMetadata(MessageBoxPlace.Conversation, (d, _) => ((MessageBoxView)d).ApplyPlace()));

    /// <summary>What stands beside the button, such as 開在 of the start page.</summary>
    public static readonly DependencyProperty RowContentProperty = DependencyProperty.Register(nameof(RowContent), typeof(object), typeof(MessageBoxView));

    /// <summary>How high the text grows before it scrolls.</summary>
    public static readonly DependencyProperty TextMaxHeightProperty = DependencyProperty.Register(
        nameof(TextMaxHeight), typeof(double), typeof(MessageBoxView), new PropertyMetadata(double.PositiveInfinity, (d, _) => ((MessageBoxView)d).ApplyPlace()));

    private static readonly DependencyPropertyKey CardPaddingKey = DependencyProperty.RegisterReadOnly(nameof(CardPadding), typeof(Thickness), typeof(MessageBoxView), new PropertyMetadata());

    private static readonly DependencyPropertyKey FocusedCardPaddingKey =
        DependencyProperty.RegisterReadOnly(nameof(FocusedCardPadding), typeof(Thickness), typeof(MessageBoxView), new PropertyMetadata());

    public static readonly DependencyProperty CardPaddingProperty = CardPaddingKey.DependencyProperty;

    public static readonly DependencyProperty FocusedCardPaddingProperty = FocusedCardPaddingKey.DependencyProperty;

    private MessageBoxViewModel? _box;
    private Window? _window;

    // The next change of the text comes from a key; a paste, or a text that the app puts there, opens no list.
    private bool _isTyping;

    // What was typed ends with an @.
    private bool _isAt;

    // An input method is at work: its keys and its unfinished text are its own.
    private bool _isComposing;

    public MessageBoxView()
    {
        InitializeComponent();
        ApplyPlace();
        DataContextChanged += (_, _) => Follow(IsLoaded ? DataContext as MessageBoxViewModel : null);
        Loaded += (_, _) =>
        {
            Follow(DataContext as MessageBoxViewModel);
            _window = Window.GetWindow(this);
            _window?.LocationChanged += OnWindowMoved;
        };
        Unloaded += (_, _) =>
        {
            Follow(null);
            _window?.LocationChanged -= OnWindowMoved;
            _window = null;
        };
        CommandManager.AddPreviewCanExecuteHandler(this, OnCanPaste);
        CommandManager.AddPreviewExecutedHandler(this, OnPaste);
    }

    public MessageBoxPlace Place
    {
        get => (MessageBoxPlace)GetValue(PlaceProperty);
        set => SetValue(PlaceProperty, value);
    }

    public object? RowContent
    {
        get => GetValue(RowContentProperty);
        set => SetValue(RowContentProperty, value);
    }

    public double TextMaxHeight
    {
        get => (double)GetValue(TextMaxHeightProperty);
        set => SetValue(TextMaxHeightProperty, value);
    }

    public Thickness CardPadding => (Thickness)GetValue(CardPaddingProperty);

    public Thickness FocusedCardPadding => (Thickness)GetValue(FocusedCardPaddingProperty);

    /// <summary>Puts the keyboard in the text, once what is under way is laid out; nothing while the box is out of sight.</summary>
    public void FocusText() => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (IsVisible)
        {
            Input.Focus();
        }
    });

    // What differs between the three places (message-box-design).
    private void ApplyPlace()
    {
        var isHome = Place == MessageBoxPlace.Home;
        AutomationProperties.SetAutomationId(Panel, isHome ? "NewTaskPanel" : "ChatMessagePanel");
        AutomationProperties.SetAutomationId(Input, isHome ? "NewTaskBox" : "chat-composer");
        AutomationProperties.SetAutomationId(Send, isHome ? "NewTaskStart" : "chat-send");
        Input.FontSize = Place switch
        {
            MessageBoxPlace.Home => 16,
            MessageBoxPlace.NewChat => 15,
            _ => 14,
        };
        if (isHome)
        {
            // A text box with a height of its own ignores its numbers of lines, and it had one before its place was known.
            Input.ClearValue(MinHeightProperty);
            Input.ClearValue(MaxHeightProperty);
            (Input.MinLines, Input.MaxLines) = (3, 8);
        }
        else
        {
            (Input.MinHeight, Input.MaxHeight) = (Place == MessageBoxPlace.NewChat ? 110 : 44, TextMaxHeight);
        }

        Input.SetBinding(AutomationProperties.NameProperty, isHome ? nameof(MessageBoxViewModel.Placeholder) : nameof(MessageBoxViewModel.LabelText));
        if (isHome)
        {
            Input.SetBinding(ToolTipProperty, nameof(MessageBoxViewModel.Placeholder));
        }
        else
        {
            Input.ClearValue(ToolTipProperty);
        }

        // On the start page the button is for the mouse and the hint has a line of its own under the box.
        Send.Focusable = !isHome;
        HintLine.Visibility = isHome ? Visibility.Collapsed : Visibility.Visible;
        MentionPopup.Placement = Place == MessageBoxPlace.Conversation ? PlacementMode.Top : PlacementMode.Bottom;
        SetValue(CardPaddingKey, new Thickness(isHome ? 12 : 9));
        SetValue(FocusedCardPaddingKey, new Thickness(isHome ? 11 : 8));

        Edge.SetResourceReference(Border.BorderBrushProperty, "App.Brush.Line");
        (Edge.BorderThickness, Edge.Padding, Panel.MaxWidth) = Place == MessageBoxPlace.Conversation
            ? (new Thickness(0, 1, 0, 0), new Thickness(12, 8, 12, 8), 760)
            : (default(Thickness), default(Thickness), double.PositiveInfinity);
    }

    private void Follow(MessageBoxViewModel? box)
    {
        _box?.CaretMoved -= OnCaretMoved;
        _box?.Mention.PropertyChanged -= OnMentionChanged;
        _box = box;
        _box?.CaretMoved += OnCaretMoved;
        _box?.Mention.PropertyChanged += OnMentionChanged;
    }

    // Two views may stand on one box, and only the one in sight opens the list.
    private void OnMentionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MentionListViewModel.IsOpen))
        {
            MentionPopup.IsOpen = _box is { Mention.IsOpen: true } && IsVisible;
        }
    }

    private void OnWindowMoved(object? sender, EventArgs e) => _box?.CloseMentions();

    // ---------- the text ----------

    private void OnCaretMoved(object? sender, EventArgs e)
    {
        if (_box is not null)
        {
            Input.CaretIndex = _box.Caret;
        }
    }

    private void OnTyped(object sender, TextCompositionEventArgs e)
    {
        (_isTyping, _isAt) = (true, e.Text.EndsWith('@'));
        if (_isComposing)
        {
            _isComposing = false;

            // The input method may have put its text there before it said that it is done.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, TakeText);
        }
    }

    // The unfinished text of an input method; empty again when it was given up.
    private void OnComposing(object sender, TextCompositionEventArgs e) => _isComposing = e.TextComposition.CompositionText.Length > 0;

    private void OnTextChanged(object sender, TextChangedEventArgs e) => TakeText();

    private void TakeText()
    {
        if (_isComposing || _box is null || _box.Text == Input.Text)
        {
            return;
        }

        if (_isTyping)
        {
            _isTyping = false;
            _box.Type(Input.Text, Input.CaretIndex, _isAt);
        }
        else
        {
            _box.Text = Input.Text;
        }
    }

    private void OnSelectionChanged(object sender, RoutedEventArgs e)
    {
        // The new chat and the conversation share one box: the one out of sight has a caret too.
        if (IsVisible && !_isComposing && _box is { Mention.IsOpen: true } && _box.Text == Input.Text)
        {
            _box.MoveCaret(Input.CaretIndex);
        }
    }

    private void OnInputFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        // The start page has the focus whenever it shows, mostly for nothing: its lists wait for the first key.
        if (Place != MessageBoxPlace.Home)
        {
            _box?.ReadFiles();
        }
    }

    private void OnInputLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        (_isTyping, _isComposing) = (false, false);
        _box?.CloseMentions();
        TakeText();
    }

    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        // Key.ImeProcessed: the input method took the key.
        if (_box is null || _isComposing || e.Key == Key.ImeProcessed)
        {
            return;
        }

        var modifiers = e.KeyboardDevice.Modifiers;
        if (modifiers == ModifierKeys.None && MentionKeyOf(e.Key) is { } key && _box.Press(key))
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Tab && modifiers == ModifierKeys.Shift && _box.Attachments.Count > 0)
        {
            FocusCard(_box.Attachments[^1]);
            e.Handled = true;
        }
        else if (e.Key is Key.Back or Key.Delete)
        {
            (_isTyping, _isAt) = (true, false);
        }
    }

    private static MentionKey? MentionKeyOf(Key key) => key switch
    {
        Key.Up => MentionKey.Up,
        Key.Down => MentionKey.Down,
        Key.PageUp => MentionKey.PageUp,
        Key.PageDown => MentionKey.PageDown,
        Key.Enter => MentionKey.Enter,
        Key.Tab => MentionKey.Tab,
        Key.Escape => MentionKey.Escape,
        _ => null,
    };

    // A caret key that had nothing to move must not switch the page of the rail or a tab above the box.
    private void OnUnusedKey(object sender, KeyEventArgs e) =>
        e.Handled |= e.Key is Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Left or Key.Right or Key.Up or Key.Down;

    // ---------- paste ----------

    private void OnCanPaste(object sender, CanExecuteRoutedEventArgs e)
    {
        // The text box itself takes text only.
        if (e.Command == ApplicationCommands.Paste && IsPastedHere(e.OriginalSource))
        {
            e.CanExecute = true;
            e.Handled = true;
        }
    }

    private void OnPaste(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Command != ApplicationCommands.Paste || _box is null || !IsPastedHere(e.OriginalSource))
        {
            return;
        }

        _isTyping = false;
        if (_box.Paste())
        {
            e.Handled = true;
        }
        else if (!ReferenceEquals(e.OriginalSource, Input))
        {
            // On a card: the text still belongs in the box.
            e.Handled = true;
            Input.Paste();
        }
    }

    private bool IsPastedHere(object source) =>
        Input.IsEnabled && (ReferenceEquals(source, Input) || (source is DependencyObject element && ItemsControl.ContainerFromElement(Cards, element) is not null));

    // ---------- attachments ----------

    private void OnCardLoaded(object sender, RoutedEventArgs e)
    {
        var card = (ListBoxItem)sender;
        card.ToolTip = new ToolTip { Content = card.DataContext, ContentTemplate = (DataTemplate)FindResource("AttachmentTip") };
    }

    private void OnCardKeyDown(object sender, KeyEventArgs e)
    {
        if (_box is null || Keyboard.FocusedElement is not ListBoxItem { DataContext: AttachmentCardViewModel card } || e.KeyboardDevice.Modifiers != ModifierKeys.None)
        {
            return;
        }

        var cards = _box.Attachments;
        var at = cards.IndexOf(card);
        switch (e.Key)
        {
            case Key.Right or Key.Down:
                FocusCard(cards[Math.Min(at + 1, cards.Count - 1)]);
                break;
            case Key.Left or Key.Up:
                FocusCard(cards[Math.Max(at - 1, 0)]);
                break;
            case Key.Home:
                FocusCard(cards[0]);
                break;
            case Key.End:
                FocusCard(cards[^1]);
                break;
            case Key.Delete or Key.Back:
                Remove(card);
                break;
            case Key.Escape:
                Input.Focus();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AttachmentCardViewModel card })
        {
            Remove(card);
        }
    }

    private void Remove(AttachmentCardViewModel card)
    {
        if (_box?.Remove(card) is { } next)
        {
            FocusCard(next);
        }
        else
        {
            Input.Focus();
        }
    }

    private void FocusCard(AttachmentCardViewModel card)
    {
        Cards.UpdateLayout();
        if (Cards.ItemContainerGenerator.ContainerFromItem(card) is ListBoxItem item)
        {
            item.BringIntoView();
            item.Focus();
        }
    }

    // ---------- the question, and the buttons ----------

    private void OnConfirmVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && IsKeyboardFocusWithin)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ConfirmNo.Focus());
        }
    }

    private void OnConfirmKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _box?.CancelQuestionCommand.Execute(null);
            Input.Focus();
            e.Handled = true;
        }
    }

    // The button goes with what it answered; the developer goes on in the text.
    private void OnGoBackToText(object sender, RoutedEventArgs e) => Input.Focus();

    private void OnSendClick(object sender, RoutedEventArgs e)
    {
        if (Send.IsKeyboardFocused)
        {
            Input.Focus();
        }
    }

    // ---------- the permission menu ----------

    private void OnModeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.Down)
        {
            OpenModes();
            e.Handled = true;
        }
    }

    private void OnModeClick(object sender, RoutedEventArgs e) => OpenModes();

    // Built when it opens: the title, and one entry per mode that its number picks too.
    private void OpenModes()
    {
        if (_box is not { Mode: { IsSwitching: false } mode } box)
        {
            return;
        }

        var menu = new ContextMenu { Style = (Style)FindResource("ModeMenu"), PlacementTarget = ModeButton, Placement = PlacementMode.Top, MaxWidth = 380 };
        AutomationProperties.SetAutomationId(menu, "chat-mode-menu");
        AutomationProperties.SetName(menu, mode.MenuTitle);
        var title = new TextBlock { Text = mode.MenuTitle, FontSize = 12 };
        title.SetResourceReference(TextBlock.ForegroundProperty, "App.Brush.Muted");
        menu.Items.Add(new MenuItem { Style = (Style)FindResource("App.MenuHeader"), Header = title });
        foreach (var choice in mode.Choices)
        {
            var item = new MenuItem
            {
                Style = (Style)FindResource("ModeChoice"),
                Header = choice,
                IsChecked = choice.Mode == mode.Mode,
                Tag = menu.Items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            };
            AutomationProperties.SetAutomationId(item, "chat-mode-" + choice.Mode.ToCliValue());
            AutomationProperties.SetName(item, choice.Text);
            item.Click += (_, _) => Pick(choice.Mode);
            menu.Items.Add(item);
        }

        menu.Opened += (_, _) => menu.Items.OfType<MenuItem>().FirstOrDefault(i => i.IsChecked)?.Focus();
        menu.PreviewKeyDown += (_, e) =>
        {
            var number = e.Key switch
            {
                >= Key.D1 and <= Key.D9 => e.Key - Key.D0,
                >= Key.NumPad1 and <= Key.NumPad9 => e.Key - Key.NumPad0,
                _ => 0,
            };
            if (number > 0 && number <= mode.Choices.Count)
            {
                e.Handled = true;
                menu.IsOpen = false;
                Pick(mode.Choices[number - 1].Mode);
            }
        };
        menu.IsOpen = true;

        void Pick(PermissionMode picked)
        {
            box.PickModeCommand.Execute(picked);
            FocusText();
        }
    }

    // ---------- the list of files ----------

    private void OnMentionPressed(object sender, MouseButtonEventArgs e)
    {
        // Handled before the list can take the focus from the text.
        e.Handled = true;
        if (sender is FrameworkElement { DataContext: MentionRow row })
        {
            _box?.Mark(row.Entry);
        }
    }

    private void OnMentionSelected(object sender, SelectionChangedEventArgs e)
    {
        if (Mentions.SelectedItem is { } row)
        {
            Mentions.ScrollIntoView(row);
        }
    }

    // A popup keeps its place while what it stands at grows; a changed offset lets it look again.
    private void OnCardSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (MentionPopup.IsOpen)
        {
            MentionPopup.VerticalOffset += 1;
            MentionPopup.VerticalOffset -= 1;
        }
    }
}
