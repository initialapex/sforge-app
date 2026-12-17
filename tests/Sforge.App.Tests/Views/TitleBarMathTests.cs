using System.Windows;
using Sforge.App.Views.Chrome;

namespace Sforge.App.Tests.Views;

public sealed class TitleBarMathTests
{
    [Fact]
    [Trait("AC", "titlebar.maximized-inset")]
    public void MaximizedInset_At200Percent_IsTheSpillInDips()
    {
        var inset = TitleBarMath.MaximizedInset(new ScreenRect(-13, -13, 2893, 1717), new ScreenRect(0, 0, 2880, 1704), 2.0);

        Assert.Equal(new Thickness(6.5), inset);
    }

    [Fact]
    [Trait("AC", "titlebar.maximized-inset")]
    public void MaximizedInset_At100Percent_IsTheSpillInPixels()
    {
        var inset = TitleBarMath.MaximizedInset(new ScreenRect(-8, -8, 1928, 1048), new ScreenRect(0, 0, 1920, 1040), 1.0);

        Assert.Equal(new Thickness(8), inset);
    }

    [Fact]
    [Trait("AC", "titlebar.maximized-inset")]
    public void MaximizedInset_WindowInsideTheWorkArea_IsZero()
    {
        var inset = TitleBarMath.MaximizedInset(new ScreenRect(100, 100, 900, 700), new ScreenRect(0, 0, 1920, 1040), 1.0);

        Assert.Equal(new Thickness(0), inset);
    }

    [Fact]
    [Trait("AC", "titlebar.maximized-inset")]
    public void MaximizedInset_OnASecondMonitor_UsesThatWorkArea()
    {
        var inset = TitleBarMath.MaximizedInset(new ScreenRect(1912, -8, 3848, 1048), new ScreenRect(1920, 0, 3840, 1040), 1.0);

        Assert.Equal(new Thickness(8), inset);
    }
}
