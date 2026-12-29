using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views.Stage;

/// <summary>
/// The panel at a quiet agent, below its figure or its row. It is a popup of its own because the web page of the chat is
/// drawn over everything else in the window. It goes with a press elsewhere, also in that page, and when the window moves.
/// </summary>
internal sealed partial class QuietPanel : Popup
{
    // From the edges of the window.
    private const double Edge = 8;

    private Window? _window;

    static QuietPanel()
    {
        // A popup says that it is collapsed also while it is open, and who walks the visible elements, as the UI tests do,
        // does not look into it. It takes no room either way.
        VisibilityProperty.OverrideMetadata(typeof(QuietPanel), new FrameworkPropertyMetadata(Visibility.Visible, null, (_, value) => value));
    }

    public QuietPanel()
    {
        InitializeComponent();
        CustomPopupPlacementCallback = Place;
        Opened += (_, _) => FocusLater(ShowButton);
        DataContextChanged += (_, e) =>
        {
            (e.OldValue as QuietPanelViewModel)?.PropertyChanged -= OnPanelChanged;
            (e.NewValue as QuietPanelViewModel)?.PropertyChanged += OnPanelChanged;
        };
        Root.IsKeyboardFocusWithinChanged += (_, e) =>
        {
            // A press in the web page of the chat is no event of this window, but it takes the focus. A button that hides
            // gives the focus to the next one, so what counts is where it is in the end.
            if (e.NewValue is false)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                {
                    if (!Root.IsKeyboardFocusWithin && Panel is { IsBusy: false })
                    {
                        Panel.CloseCommand.Execute(null);
                    }
                });
            }
        };
    }

    /// <summary>The figure or the row of an agent, where the panel stands; null when it is out of sight.</summary>
    public Func<string, FrameworkElement?>? TargetOf { get; set; }

    /// <summary>Takes the focus when the figure or row that had it is gone.</summary>
    public Action? FocusFallback { get; set; }

    private QuietPanelViewModel? Panel => DataContext as QuietPanelViewModel;

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(QuietPanelViewModel.IsOpen) when Panel is { IsOpen: true, AgentId: { } id }:
                PlacementTarget = TargetOf?.Invoke(id);
                Watch(PlacementTarget is null ? null : Window.GetWindow(PlacementTarget));
                IsOpen = true;
                break;
            case nameof(QuietPanelViewModel.IsOpen):
                Leave();
                break;
            case nameof(QuietPanelViewModel.IsConfirming) when Panel is { IsConfirming: true }:
                FocusLater(NoButton);
                break;
        }
    }

    // The focus goes back to where it came from, unless the developer has put it somewhere else already.
    private void Leave()
    {
        var hadFocus = Root.IsKeyboardFocusWithin;
        IsOpen = false;
        Watch(null);
        if (!hadFocus)
        {
            return;
        }

        if (PlacementTarget is not { IsVisible: true } || !PlacementTarget.Focus())
        {
            FocusFallback?.Invoke();
        }
    }

    private void FocusLater(UIElement button) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (IsOpen)
        {
            button.Focus();
        }
    });

    private void Watch(Window? window)
    {
        _window?.LocationChanged -= OnWindowChanged;
        _window?.SizeChanged -= OnWindowChanged;
        _window?.PreviewMouseDown -= OnPress;
        _window = window;
        _window?.LocationChanged += OnWindowChanged;
        _window?.SizeChanged += OnWindowChanged;
        _window?.PreviewMouseDown += OnPress;
    }

    private void OnWindowChanged(object? sender, EventArgs e) => Panel?.CloseCommand.Execute(null);

    // The presses in the panel come here too.
    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source || PresentationSource.FromDependencyObject(source) != PresentationSource.FromVisual(Root))
        {
            Panel?.CloseCommand.Execute(null);
        }
    }

    // In the middle below the figure or row, inside the window. The sizes that come in and the place that goes out are in
    // pixels of the screen.
    private CustomPopupPlacement[] Place(Size popup, Size target, Point offset)
    {
        var left = (target.Width - popup.Width) / 2;
        if (PlacementTarget is FrameworkElement { ActualWidth: > 0 } element && _window is { Content: FrameworkElement content } && content.IsAncestorOf(element))
        {
            var scale = target.Width / element.ActualWidth;
            var x = element.TransformToAncestor(content).Transform(default).X * scale;
            left = Math.Clamp(x + left, Edge * scale, Math.Max(Edge * scale, ((content.ActualWidth - Edge) * scale) - popup.Width)) - x;
        }

        return [new CustomPopupPlacement(new Point(left, target.Height), PopupPrimaryAxis.Horizontal)];
    }
}
