using System.Windows;

namespace Sforge.App.Views;

/// <summary>Asks an <see cref="ViewModels.OlderVersionQuestion"/> before the main window exists; <see cref="Window.ShowDialog"/> gives true to end the older version.</summary>
public partial class OlderVersionWindow : Window
{
    public OlderVersionWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => CancelButton.Focus();
    }

    private void OnEndClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
