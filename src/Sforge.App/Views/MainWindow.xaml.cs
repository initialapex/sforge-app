using System.Windows;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Coming back from a terminal fix re-checks the environment (APP-18); the ViewModel decides whether to.
        Activated += async (_, _) =>
        {
            if (DataContext is AppWindowViewModel window)
            {
                await window.OnActivatedAsync();
            }
        };
    }
}
