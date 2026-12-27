using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>The list of the workspaces page as the mockup has it (screen-design decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class ListLookTests
{
    [Theory]
    [InlineData(1099, 248)]
    [InlineData(1100, 300)]
    public void TheListIsNarrow_InAWindowNarrowerThan1100(double window, double list) => Alone(b => b.Put(A, new BenchWork("w1")), b =>
    {
        b.Resize(window);
        b.Click("NavWorkspaces");

        Assert.Equal(list, b.Place("WorkspacesListPane").Width, 0.5);
    });

    [Fact]
    public void ACountdown_HasUndoInThePlaceOfTheTwoButtons() => Alone(b => b.Put(A, new BenchWork("w1")), b =>
    {
        b.AskIn(A, "w1", "q1");
        b.Click("NavWorkspaces");
        b.Click("WorkspaceOpen-w1");
        var chat = b.Place("WorkspaceChat-w1");
        b.Pass(TimeSpan.FromSeconds(1));

        b.Click("DetailQuestionOption-q1-0-1");

        Assert.False(b.Shows("WorkspaceOpen-w1"));
        Assert.False(b.Shows("WorkspaceChat-w1"));
        var undo = b.Place("WorkspaceUndo-w1");
        Assert.Equal((chat.Right, chat.Top), (undo.Right, undo.Top));

        b.Click("WorkspaceUndo-w1");
        Assert.True(b.Shows("WorkspaceOpen-w1"));
        Assert.True(b.Shows("WorkspaceChat-w1"));
    });
}
