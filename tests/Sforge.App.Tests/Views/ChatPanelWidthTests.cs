using System.Globalization;
using Sforge.App.Views;

namespace Sforge.App.Tests.Views;

/// <summary>The expanded chat panel is 40 % of the window, from 320 to 400 wide (mockup-v2 decision).</summary>
public sealed class ChatPanelWidthTests
{
    [Theory]
    [InlineData(1280.0, 400.0)]
    [InlineData(985.0, 394.0)]
    [InlineData(700.0, 320.0)]
    public void Width_FollowsTheWindow(double window, double panel) =>
        Assert.Equal(panel, new ChatPanelWidthConverter().Convert(window, typeof(double), null, CultureInfo.InvariantCulture));
}
