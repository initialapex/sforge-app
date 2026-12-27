using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>The header of the right side is one for the content and the chat: a switch moves nothing (screen-design decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class RightHeaderTests
{
    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 500)]
    public void TheButtons_StandInTheSamePlace_BesideTheContentAndTheChat(double width, double height) => InGroup(b => b.Put(A, new BenchWork("w1")), b =>
    {
        string[] ids = ["DetailTitle", "DetailShowContent", "DetailShowChat", "DetailOpenFolder", "DetailOpenTerminal"];
        b.Resize(width, height);
        b.Click("NavWorkspaces");
        b.Click("WorkspaceOpen-app-w1");
        b.WaitFor("DetailAbandon");
        var content = ids.Select(id => (id, b.Place(id))).ToList();

        b.Click("DetailShowChat");
        b.WaitFor("ChatWebView");

        Assert.Equal(content, ids.Select(id => (id, b.Place(id))));

        // Its dialog cannot be drawn over the chat, so the button does not show there.
        Assert.False(b.Shows("DetailAbandon"));
    });
}
