using System.Windows.Input;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>
/// After a real key WPF's ListBox selects the item that the keyboard focus moves to. The keys of the bench are no input to
/// WPF, so these tests say that the last one came from the keyboard.
/// </summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class RealKeyFocusTests
{
    private static void LastInputWasAKey() =>
        typeof(InputManager).GetProperty(nameof(InputManager.MostRecentInputDevice))!.GetSetMethod(nonPublic: true)!
            .Invoke(InputManager.Current, [Keyboard.PrimaryDevice]);

    [Fact]
    [Trait("AC", "workspaces.keys")]
    public void AnArrowMovesOnlyTheFocus() => Alone(b => b.Put(A, new BenchWork("w1"), new BenchWork("w2")), b =>
    {
        b.Click("NavWorkspaces");
        var rows = b.Rows;
        b.Click(rows[0].Replace("Row", "Open", StringComparison.Ordinal));
        var title = b.Text("DetailTitle");
        b.FocusRow(rows[0]);

        LastInputWasAKey();
        ViewHost.Press(Key.Down);

        Assert.Equal(rows[1], b.FocusedRow);
        Assert.Equal(title, b.Text("DetailTitle"));
        Assert.True(b.IsSelected(rows[0]));
    });

    [Theory]
    [InlineData("WorkspaceOpen-w1")]
    [InlineData("WorkspaceChat-w1")]
    [Trait("AC", "workspaces.split")]
    public void WhenTheSelectedWorkspaceEnds_TheRowThatGetsTheFocusIsNotOpened(string pressed) => Alone(b => b.Put(A, new BenchWork("w1"), new BenchWork("w2")), b =>
    {
        b.Click("NavWorkspaces");
        b.Click(pressed);
        Assert.True(b.IsSelected("WorkspaceRow-w1"));

        LastInputWasAKey();
        b.Put(A, new BenchWork("w2"));

        b.WaitFor("WorkspacesNoneSelected");
        Assert.False(b.IsSelected("WorkspaceRow-w2"));
    });
}
