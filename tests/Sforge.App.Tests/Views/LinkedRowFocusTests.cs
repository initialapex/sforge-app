using System.Windows.Input;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>The keyboard focus is on the row of a new task when that becomes the row of its workspace.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class LinkedRowFocusTests
{
    private const string Request = "Add a dark mode";

    private static void Started(Action<AppBench, string> test) => InGroup(b => b.Put(A, new BenchWork("w1"), new BenchWork("w2")), b =>
    {
        b.WaitFor("HomePage");
        b.Type("NewTaskBox", Request);
        b.Click("NewTaskStart");
        b.WaitForRightChat(Request);

        // Its agent began last: its row takes the place of the new task's.
        b.Pass(TimeSpan.FromMinutes(1));
        b.Agent(A, "w1");
        test(b, $"app-{Assert.Single(b.Claudes).SessionId:D}");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheFocus_GoesWithTheRow_AndEnterOpensTheSameTask(bool isOnButton) => Started((b, key) =>
    {
        if (isOnButton)
        {
            b.Focus("PendingChat-" + key);
        }
        else
        {
            b.FocusRow("PendingRow-" + key);
        }

        b.Link(A, b.Claudes[0].SessionId, "w9");

        Assert.False(b.Shows("PendingRow-" + key));
        Assert.True(b.IsSelected("WorkspaceRow-app-w9"));
        Assert.Contains(Request, b.RightChat.Text, StringComparison.Ordinal);
        Assert.Equal("WorkspaceRow-app-w9", b.FocusedRow);

        ViewHost.Press(Key.Enter);
        Assert.Equal(TitleOf(A, "w9"), b.Text("DetailTitle"));
    });

    // Something else shows on the right, so the row of the task is not the selected one.
    [Fact]
    public void TheFocus_GoesWithARowThatIsNotSelected() => Started((b, key) =>
    {
        b.Click("WorkspaceRow-app-w1");
        b.FocusRow("PendingRow-" + key);

        b.Link(A, b.Claudes[0].SessionId, "w9");

        Assert.Equal("WorkspaceRow-app-w9", b.FocusedRow);
        Assert.True(b.IsSelected("WorkspaceRow-app-w1"));
        Assert.Equal(TitleOf(A, "w1"), b.Text("DetailTitle"));
    });
}
