using System.Windows;
using MaterialDesignThemes.Wpf;
using Sforge.App.ViewModels;
using Sforge.App.Views.Chrome;

namespace Sforge.App.Views;

public partial class MainWindow : Window
{
    public MainWindow(SnackbarMessageQueue messages)
    {
        InitializeComponent();

        // Short messages from the ViewModels (INotificationService) arrive through this shared queue.
        MainSnackbar.MessageQueue = messages;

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

    // Window state is the View's business; the ViewModel only provides the button names.
    private void OnMinimizeClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void OnMaximizeClick(object sender, RoutedEventArgs e) => TitleBarChrome.ToggleMaximize(this);

    private void OnCloseClick(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    // The repository menu opens below its button, like a drop-down.
    private void OnRepoButtonClick(object sender, RoutedEventArgs e)
    {
        var menu = RepoButton.ContextMenu;
        menu.PlacementTarget = RepoButton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
