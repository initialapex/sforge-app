using System.Windows.Controls;

namespace Sforge.App.Views;

public partial class CloneView : UserControl
{
    public CloneView()
    {
        InitializeComponent();

        // The page opens to paste an address: the address field takes the keyboard focus.
        Loaded += (_, _) => UrlBox.Focus();
    }
}
