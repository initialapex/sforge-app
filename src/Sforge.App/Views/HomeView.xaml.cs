using System.Windows.Controls;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>The start page. View concern only: the box takes the focus whenever the page shows, or is asked for again.</summary>
public partial class HomeView : UserControl
{
    private HomeViewModel? _page;

    public HomeView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Follow(DataContext as HomeViewModel);
            FocusBox();
        };
        Unloaded += (_, _) => Follow(null);
    }

    // The page outlives its view.
    private void Follow(HomeViewModel? page)
    {
        _page?.BoxFocusRequested -= OnBoxFocusRequested;
        _page = page;
        _page?.BoxFocusRequested += OnBoxFocusRequested;
    }

    private void OnBoxFocusRequested(object? sender, EventArgs e) => FocusBox();

    // After layout, and after the click on the rail has given its item the focus.
    private void FocusBox() => TaskMessageBox.FocusText();
}
