using Sforge.App.Core.Notes;

namespace Sforge.App.Core.Tests.Notes;

/// <summary>Where the floating icon and the note box go (floating.place).</summary>
public class FloatingPlacementTests
{
    private const double Icon = 44;
    private const double BoxWidth = 400;
    private const double BoxHeight = 120;

    private static readonly ScreenRect WorkArea = new(0, 0, 1920, 1040);

    [Fact]
    [Trait("AC", "floating.place")]
    public void Start_RememberedOutsideEveryWorkArea_IsTheBottomRightOfThePrimary()
    {
        var place = FloatingPlacement.Start(new ScreenRect(2500, 300, Icon, Icon), Icon, [WorkArea], WorkArea);

        Assert.Equal(
            new ScreenRect(1920 - FloatingPlacement.Margin - Icon, 1040 - FloatingPlacement.Margin - Icon, Icon, Icon),
            place);
    }

    [Fact]
    [Trait("AC", "floating.place")]
    public void Start_NothingRemembered_IsTheBottomRightOfThePrimary()
    {
        var place = FloatingPlacement.Start(null, Icon, [WorkArea], WorkArea);

        Assert.Equal(
            new ScreenRect(1920 - FloatingPlacement.Margin - Icon, 1040 - FloatingPlacement.Margin - Icon, Icon, Icon),
            place);
    }

    [Fact]
    [Trait("AC", "floating.place")]
    public void Start_RememberedInsideAWorkArea_IsKept()
    {
        var remembered = new ScreenRect(300, 200, Icon, Icon);

        Assert.Equal(remembered, FloatingPlacement.Start(remembered, Icon, [WorkArea], WorkArea));
    }

    [Fact]
    [Trait("AC", "floating.place")]
    public void Clamp_PartlyOutsideBottomRight_IsPulledBackInside()
    {
        var placed = FloatingPlacement.Clamp(new ScreenRect(1900, 1020, Icon, Icon), WorkArea);

        Assert.Equal(new ScreenRect(1920 - Icon, 1040 - Icon, Icon, Icon), placed);
    }

    [Fact]
    [Trait("AC", "floating.place")]
    public void Clamp_PartlyOutsideTopLeft_IsPulledBackInside()
    {
        var placed = FloatingPlacement.Clamp(new ScreenRect(-10, -5, Icon, Icon), WorkArea);

        Assert.Equal(new ScreenRect(0, 0, Icon, Icon), placed);
    }

    [Fact]
    [Trait("AC", "floating.place")]
    public void Clamp_Inside_StaysWhereItWasDropped()
    {
        var dropped = new ScreenRect(800, 500, Icon, Icon);

        Assert.Equal(dropped, FloatingPlacement.Clamp(dropped, WorkArea));
    }

    [Fact]
    [Trait("AC", "floating.place")]
    public void NoteBox_IconOnTheRightHalf_OpensToItsLeft_8PxApart()
    {
        var icon = new ScreenRect(1852, 500, Icon, Icon);

        var (x, y) = FloatingPlacement.NoteBox(icon, BoxWidth, BoxHeight, WorkArea);

        Assert.Equal(1852 - FloatingPlacement.Gap - BoxWidth, x);
        Assert.InRange(y, 0, 1040 - BoxHeight);
    }

    [Fact]
    [Trait("AC", "floating.place")]
    public void NoteBox_IconOnTheLeftHalf_OpensToItsRight_8PxApart()
    {
        var icon = new ScreenRect(100, 500, Icon, Icon);

        var (x, y) = FloatingPlacement.NoteBox(icon, BoxWidth, BoxHeight, WorkArea);

        Assert.Equal(100 + Icon + FloatingPlacement.Gap, x);
        Assert.InRange(y, 0, 1040 - BoxHeight);
    }

    [Fact]
    [Trait("AC", "floating.place")]
    public void NoteBox_IconAtTheBottom_StaysInsideTheWorkArea()
    {
        var icon = new ScreenRect(1852, 1040 - FloatingPlacement.Margin - Icon, Icon, Icon);

        var (_, y) = FloatingPlacement.NoteBox(icon, BoxWidth, BoxHeight, WorkArea);

        Assert.InRange(y, 0, 1040 - BoxHeight);
    }
}
