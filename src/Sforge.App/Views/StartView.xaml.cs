using System.Windows;
using System.Windows.Controls;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

public partial class StartView : UserControl
{
    public StartView()
    {
        InitializeComponent();
    }

    // Drag and drop is UI plumbing: the View hands the dropped paths to the ViewModel, which decides what opens.
    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (DataContext is StartViewModel start && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            start.Drop(paths);
        }
    }
}
