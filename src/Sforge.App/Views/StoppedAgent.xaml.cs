using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Sforge.App.Views;

/// <summary>The reply box of an agent that stopped and the output of one that failed; merged into the resources of a view.</summary>
public partial class StoppedAgent : ResourceDictionary
{
    public StoppedAgent()
    {
        InitializeComponent();
    }

    // Another text, or the same one opened again, starts at its beginning.
    private void OnPausedTextShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is ScrollViewer text)
        {
            text.ScrollToTop();
        }
    }

    // The end of the output is what was written last.
    private void OnFailureOutputShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is TextBox output)
        {
            output.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, output.ScrollToEnd);
        }
    }
}
