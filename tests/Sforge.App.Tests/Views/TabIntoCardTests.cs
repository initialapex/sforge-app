using System.Windows;
using System.Windows.Input;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>Tab in 總覽 with a row expanded: from the row through its card, then out of the list (the keyboard table of the mockup).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class TabIntoCardTests
{
    private const string Row1 = "OverviewWorkspace-tools-b1";
    private const string AfterList = "OverviewEditGroup";

    private static void Arrange(InPlaceBench b)
    {
        b.H.Put(B, new Shop("b1") { Questions = 1 }, new Shop("b2"));
        b.AskCommand(B, "b1", "p1");
        b.AskCommand(B, "b2", "p2");
    }

    // The list takes the key, or WPF moves the focus as it does for a key that nobody took.
    private static void Tab(ModifierKeys modifiers = ModifierKeys.None)
    {
        if (Keyboard.FocusedElement is not UIElement || !ViewHost.Press(Key.Tab, modifiers))
        {
            var request = new TraversalRequest(modifiers == ModifierKeys.Shift ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next);
            _ = Keyboard.FocusedElement switch
            {
                UIElement element => element.MoveFocus(request),
                FrameworkContentElement element => element.MoveFocus(request),
                _ => false,
            };
            ViewHost.Drain();
        }
    }

    [Fact]
    public void Tab_GoesFromTheRowThroughItsCard_AndThenOutOfTheList() => InPlaceBench.Run(Arrange, b =>
    {
        b.Enter(Row1);
        List<string?> stops = [];
        for (var i = 0; i < 6 && ViewHost.Focused != AfterList; i++)
        {
            Tab();
            stops.Add(ViewHost.Focused);
        }

        Assert.Equal(["DetailPermissionCommand-p1", "DetailPermissionDeny-p1", "DetailPermissionAllow-p1", AfterList], stops);
    });

    [Fact]
    public void ShiftTab_GoesBackThroughTheCard_ToTheRow() => InPlaceBench.Run(Arrange, b =>
    {
        b.Enter(Row1);
        b.Focus("DetailPermissionDeny-p1");

        Tab(ModifierKeys.Shift);
        Assert.Equal("DetailPermissionCommand-p1", ViewHost.Focused);
        Tab(ModifierKeys.Shift);
        Assert.Equal(Row1, ViewHost.Focused);
    });

    [Fact]
    public void Tab_OnTheTitleOfTheNextMatter_GoesOnInItsCard() => InPlaceBench.Run(Arrange, b =>
    {
        b.Click(Row1);
        b.Click("DetailPermissionAllow-p1");
        Assert.Equal("DetailWaitCardTitleText", ViewHost.Focused);

        Tab();

        Assert.Equal("DetailOpenCardOption-b1-q1-0", ViewHost.Focused);
    });

    [Fact]
    public void WithNothingExpanded_TheListIsOneStop() => InPlaceBench.Run(Arrange, b =>
    {
        b.Focus(Row1);
        Tab();
        Assert.Equal(AfterList, ViewHost.Focused);
        Tab(ModifierKeys.Shift);
        Assert.Equal(Row1, ViewHost.Focused);
    });
}
