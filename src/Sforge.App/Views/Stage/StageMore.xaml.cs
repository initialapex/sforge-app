using System.Globalization;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Sforge.App.Views.Stage;

/// <summary>The last place of a stage that has no room for every figure (status-more).</summary>
internal sealed partial class StageMore : Button
{
    public StageMore() => InitializeComponent();

    public void Show(int count, string left, string list)
    {
        (Count.Text, Left.Text, List.Text) = ("+" + count.ToString(CultureInfo.InvariantCulture), left, list);
        AutomationProperties.SetName(this, left + " " + list);
    }
}
