using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using MaterialDesignThemes.Wpf;
using Sforge.App.ViewModels;
using Sforge.App.Views.Chrome;

namespace Sforge.App.Views;

public partial class MainWindow : Window
{
    public MainWindow(SnackbarMessageQueue messages)
    {
        InitializeComponent();
        TitleContent.RepositoryName = RepoName;
        DataContextChanged += OnDataContextChanged;

        // Short messages from the ViewModels (INotificationService) arrive through this shared queue.
        MainSnackbar.MessageQueue = messages;
        MainSnackbar.Loaded += OnSnackbarLoaded;

        // The title bar: Snap Layouts on the maximize button and the maximized inset (after InitializeComponent,
        // so its hook answers WM_NCHITTEST before WindowChrome's).
        TitleBarChrome.Attach(this, TitleBar, MaximizeButton, Root);

        // Coming back from a terminal fix re-checks the environment (APP-18); the ViewModel decides whether to.
        Activated += async (_, _) =>
        {
            if (DataContext is AppWindowViewModel window)
            {
                await window.OnActivatedAsync();
            }
        };
    }

    // A message's action button (看對話 after answers were sent, 立即重新啟動 after a language change) carries an
    // AutomationId and the text color for the bar, which is dark in the light theme and light in the dark one: the
    // toolkit's own choice, the theme's secondary color, is not readable there. The resource reference follows a theme
    // switch. The toolkit's style comes from the Snackbar's theme style, whose resources are not reachable by key, so it
    // is extended once it is applied.
    private void OnSnackbarLoaded(object sender, RoutedEventArgs e)
    {
        MainSnackbar.Loaded -= OnSnackbarLoaded;
        MainSnackbar.ActionButtonStyle = new Style(typeof(Button), MainSnackbar.ActionButtonStyle)
        {
            Setters =
            {
                new Setter(AutomationProperties.AutomationIdProperty, "MainSnackbarAction"),
                new Setter(ForegroundProperty, new DynamicResourceExtension("App.Brush.SnackbarAction")),
            },
        };
    }

    // Esc comes here from wherever the focus is once nothing on its way took it (esc-anywhere decision). It is no key binding
    // like the window's other keys: a binding takes its key also while there is nothing to do, and what WPF takes the browser
    // does not hand to its page, which has an Esc of its own.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e is { Handled: false, Key: Key.Escape, KeyboardDevice.Modifiers: ModifierKeys.None } && DataContext is AppWindowViewModel window)
        {
            e.Handled = window.LeaveAgent();
        }
    }

    /// <summary>
    /// Closing only hides the window to the tray (close-question-moves-to-exit); after 結束 it asks first while agents
    /// work (close-while-running), and the ViewModel ends the app afterwards.
    /// </summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (DataContext is not AppWindowViewModel window)
        {
            return;
        }

        if (!window.IsExiting)
        {
            e.Cancel = true;
            Hide();
            window.OnWindowHidden();
            return;
        }

        if (!window.RequestClose())
        {
            e.Cancel = true;
            QuickNotes.QuickNoteWindows.ShowWindow(this);
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is AppWindowViewModel old)
        {
            old.CloseConfirmed -= OnCloseConfirmed;
            old.ShowRequested -= OnShowRequested;
            old.TitleFocusRequested -= OnTitleFocusRequested;
        }

        if (e.NewValue is AppWindowViewModel window)
        {
            window.CloseConfirmed += OnCloseConfirmed;
            window.ShowRequested += OnShowRequested;
            window.TitleFocusRequested += OnTitleFocusRequested;
        }
    }

    // The app ends here: the hidden main window, the floating icon, and the note box never end it themselves.
    private void OnCloseConfirmed(object? sender, EventArgs e) => Application.Current.Shutdown();

    // 結束 asks while agents work: the question must be seen, also from the tray.
    private void OnShowRequested(object? sender, EventArgs e) => QuickNotes.QuickNoteWindows.ShowWindow(this);

    private void OnTitleFocusRequested(object? sender, string? matter) => TitleFocus.Request(this, matter);

    // Window state is the View's business; the ViewModel only provides the button names.
    private void OnMinimizeClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void OnMaximizeClick(object sender, RoutedEventArgs e) => TitleBarChrome.ToggleMaximize(this);

    private void OnCloseClick(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    // Selecting the selected rail item again changes nothing, so its click goes to the shell's command; the preview
    // event still sees the selection from before the click. Other items select as usual.
    private void OnRailItemPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is TabItem { IsSelected: true, DataContext: NavigationItem item } tab
            && ItemsControl.ItemsControlFromItemContainer(tab)?.DataContext is MainViewModel shell)
        {
            shell.ShowNavigationItemCommand.Execute(item);
        }
    }

    // Undoes the dimming of the toolkit's template, which would take the count with it; the item template dims the rest.
    private void OnRailItemLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is TabItem tab && tab.Template.FindName("contentPresenter", tab) is UIElement content)
        {
            content.Opacity = 1;
        }
    }

    // A page shown in place of another under the same rail item (the workspace detail under 工作區) leaves UI
    // Automation with the old page's elements: the selected item's peer keeps its children until they are rebuilt.
    // Rebuild them once the new page has been laid out.
    private void OnPageChanged(object? sender, DataTransferEventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ResetRailAutomationChildren);

    private void ResetRailAutomationChildren()
    {
        if (UIElementAutomationPeer.CreatePeerForElement(NavigationRail) is not { } rail)
        {
            return;
        }

        foreach (var item in rail.GetChildren()?.OfType<ItemAutomationPeer>() ?? [])
        {
            if (ReferenceEquals(item.Item, NavigationRail.SelectedItem))
            {
                item.ResetChildrenCache();
            }
        }
    }

    // The repository menu opens below its button, like a drop-down.
    private void OnRepoButtonClick(object sender, RoutedEventArgs e)
    {
        var menu = RepoButton.ContextMenu;
        menu.PlacementTarget = RepoButton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    // Focus starts on the repository that is shown, so the arrows move from it to the others of its group.
    private void OnRepoMenuOpened(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (menu.Items.OfType<RepoMenuRepository>().FirstOrDefault(r => r.IsCurrent) is { } current)
            {
                (menu.ItemContainerGenerator.ContainerFromItem(current) as MenuItem)?.Focus();
            }
        });
    }

    // The model and the language menu open below their button with the right edges aligned: the buttons sit near the
    // window's right edge. IsOpen is bound to the ViewModel, so it is set without replacing the binding.
    private void OnMenuButtonClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var menu = button.ContextMenu;
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
        menu.CustomPopupPlacementCallback = (popup, target, _) =>
            [new(new Point(target.Width - popup.Width, target.Height), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)];
        menu.SetCurrentValue(ContextMenu.IsOpenProperty, true);
    }

    // Focus starts on the checked choice, so Enter keeps it and the arrows move from it.
    private void OnChoiceMenuOpened(object sender, RoutedEventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            ((ContextMenu)sender).Items.OfType<MenuItem>().FirstOrDefault(item => item.IsChecked)?.Focus());

    // Esc or a pick: focus goes back to the button, unless the developer has moved it elsewhere. That can be another
    // title bar menu, opened before this one finished closing: taking the focus from it would close it again.
    private void OnChoiceMenuClosed(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        if (Keyboard.FocusedElement is not { } focused || focused == menu || (focused is MenuItem item && menu.Items.Contains(item)))
        {
            menu.PlacementTarget?.Focus();
        }
    }
}
