using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The longest role name is short below its figure, and whole everywhere else (long-role-name).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class SpecRoleNameTests
{
    private const string Whole = "software-architect-designer";

    private static BenchWork Meeting => new(Id) { Sessions = [Listed(Ui, Whole, AgentActivity.Running)] };

    private static IEnumerable<TextBlock> Texts(DependencyObject root) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
        .Select(i => VisualTreeHelper.GetChild(root, i))
        .SelectMany(c => c is TextBlock text ? [text] : Texts(c));

    // The text shows whole, inside the place of its figure.
    private static void IsWhole(FrameworkElement figure, string text)
    {
        var block = Assert.Single(Texts(figure), t => t.IsVisible && t.Text == text);
        for (FrameworkElement e = block; e != figure; e = (FrameworkElement)VisualTreeHelper.GetParent(e))
        {
            Assert.True(LayoutInformation.GetLayoutClip(e) is not { } clip || clip.Bounds.Width >= e.RenderSize.Width - .5, $"'{text}' is cut.");
        }

        // Without the walk, which moves the whole canvas.
        var place = block.TransformToAncestor((Visual)figure.FindName("Mover")).TransformBounds(new Rect(block.RenderSize));
        Assert.InRange(place.Left, 0, figure.ActualWidth);
        Assert.InRange(place.Right, 0, figure.ActualWidth);
    }

    [Fact]
    [Trait("AC", "stage.short-name")]
    public void InACrowd_TheFigureSaysArchitect_AndTheRestSaysTheWholeName() => Run(
        (b, s) =>
        {
            for (var n = 1; n <= 4; n++)
            {
                s.Start("a" + n, "implementer", "work " + n);
            }

            // Room for six figures of 118.
            for (var i = 0; i < 4; i++)
            {
                b.Resize(b.WindowWidth + 730 - b.Place("status-stage").Width);
            }

            var figure = Assert.IsType<Button>(b["agent-" + Ui], exactMatch: false);
            Assert.InRange(figure.ActualWidth, 117, 123);
            IsWhole(figure, "architect");
            IsWhole(figure, "會議室");
            Assert.DoesNotContain(Whole, b.Text("agent-" + Ui), StringComparison.Ordinal);
            Assert.Contains(Whole, Assert.IsType<string>(figure.ToolTip), StringComparison.Ordinal);
            Assert.Contains(Whole, b.NameOf("agent-" + Ui), StringComparison.Ordinal);
            IsWhole(b["agent-a1"], "implementer");

            b.Click("status-agents");
            Assert.Contains(Whole, b.Text("agent-" + Ui), StringComparison.Ordinal);
        },
        Meeting);

    [Fact]
    [Trait("AC", "stage.short-name")]
    public void TheSentence_SaysTheWholeName_AndTheFigureTheShortOne() => Run(
        (b, s) =>
        {
            s.EndTurn();
            Assert.Contains(Whole + " 正在工作", b.NameOf("status-text"), StringComparison.Ordinal);
            IsWhole(b["agent-" + Ui], "architect");
        },
        Meeting);
}
