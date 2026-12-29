using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>Esc leads back to the lead wherever the focus is, unless it belongs to something else (esc-anywhere decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageEscTests
{
    // Two agents work with Windows' animations on, and the conversation of the first is open from its figure.
    private static void WithAnOpenAgent(Action<AppBench, StageScene> test) => Run(
        (b, s) =>
        {
            s.Start("a1", "implementer", "one");
            s.Start("a2", "implementer", "two");
            s.Say("a1", "It works.");
            b.Click("agent-a1");
            b.WaitForRightChat("It works.");
            test(b, s);
        },
        before: b => b.Motion.AnimationsEnabled = true);

    private static Window WindowOf(AppBench b) => Window.GetWindow(b["Navigation"]);

    // As a key comes while nothing in the window has the focus.
    private static bool EscOnWindow(AppBench b)
    {
        var window = WindowOf(b);
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent };
        window.RaiseEvent(args);
        ViewHost.Drain();
        return args.Handled;
    }

    private static bool IsFocusAround(AppBench b, string id) => Keyboard.FocusedElement is Visual focused && focused.IsAncestorOf(b[id]);

    private static void EscLeaves(AppBench b, bool isOnWindow = false)
    {
        Assert.True(b.Shows("agent-readonly"));
        Assert.True(isOnWindow ? EscOnWindow(b) : ViewHost.Press(Key.Escape));
        Assert.False(b.Shows("agent-readonly"));
        b.WaitForRightChat(AppBench.TalkOf(AppBench.A, Id));
    }

    [Fact]
    [Trait("AC", "stage.keys")]
    public void AfterALookAtTheContentWithTheMouse_EscGoesBack() => WithAnOpenAgent((b, _) =>
    {
        b.Click("DetailShowContent");
        b.Click("DetailShowChat");

        // The pressed button went with its page: what is around the page has the focus.
        Assert.True(IsFocusAround(b, "WorkspacesPageTitle"));
        EscLeaves(b);
    });

    [Theory]
    [InlineData(null)]
    [InlineData("NavWorkspaces")]
    [InlineData("TopBarRepoButton")]
    [InlineData("WorkspacesRefresh")]
    [InlineData("agent-back")]
    [Trait("AC", "stage.keys")]
    public void WhereverTheFocusIs_EscGoesBack(string? id) => WithAnOpenAgent((b, _) =>
    {
        for (DependencyObject? e = id is null ? null : b[id]; e is not null && (e is not UIElement element || !element.Focus()); e = VisualTreeHelper.GetParent(e))
        {
        }

        EscLeaves(b, isOnWindow: id is null);
    });

    [Fact]
    [Trait("AC", "stage.keys")]
    public void InTheContentAndOnAnotherPage_EscLeavesTheAgentOpen() => WithAnOpenAgent((b, _) =>
    {
        b.Click("DetailShowContent");
        Assert.False(EscOnWindow(b));

        b.Click("DetailShowChat");
        b.Click("NavIssues");
        Assert.False(EscOnWindow(b));

        b.Click("NavWorkspaces");
        EscLeaves(b);
    });

    [Fact]
    [Trait("AC", "stage.keys")]
    public void InTheLeadsConversation_EscStaysFree_ForTheWebPage() => WithAnOpenAgent((b, _) =>
    {
        b.Click("agent-lead");
        Assert.False(b.Shows("agent-readonly"));

        // What WPF takes, the browser does not hand to its page.
        Assert.False(ViewHost.Press(Key.Escape));
        Assert.False(EscOnWindow(b));
    });

    [Fact]
    [Trait("AC", "stage.keys")]
    public void AnOpenDialog_HasTheEscOfTheWindow() => WithAnOpenAgent((b, _) =>
    {
        var app = Assert.IsType<AppWindowViewModel>(WindowOf(b).DataContext);
        app.ExitCommand.Execute(null);
        ViewHost.Drain();
        Assert.True(app.IsClosing);

        Assert.False(EscOnWindow(b));

        Assert.True(b.Shows("agent-readonly"));
        app.CancelCloseCommand.Execute(null);
        ViewHost.Drain();
        EscLeaves(b);
    });

    [Fact]
    [Trait("AC", "stage.keys")]
    public void TheQuietPanel_ClosesFirst() => WithAnOpenAgent((b, s) =>
    {
        s.Pass(12);
        b.Click("agent-a2");
        Assert.True(b.Shows("agent-actions"));

        // Its focus may be elsewhere while a stop is on its way.
        var panel = Assert.IsType<StageViewModel>(b["status-text"].DataContext).Quiet;
        panel.IsBusy = true;
        Assert.False(EscOnWindow(b));
        Assert.True(b.Shows("agent-actions"));
        Assert.True(b.Shows("agent-readonly"));

        panel.IsBusy = false;
        b.Focus("agent-actions-show");
        Assert.True(ViewHost.Press(Key.Escape));
        Assert.False(b.Shows("agent-actions"));
        EscLeaves(b);
    });

    [Fact]
    [Trait("AC", "stage.keys")]
    public void AnOpenMenu_ClosesFirst() => WithAnOpenAgent((b, _) =>
    {
        b.Click("TopBarRepoButton");
        var menu = Assert.IsType<Button>(b["TopBarRepoButton"], exactMatch: false).ContextMenu;
        Assert.True(menu.IsOpen);
        Assert.True(menu.IsKeyboardFocusWithin || menu.Focus());

        Assert.True(ViewHost.Press(Key.Escape));

        Assert.False(menu.IsOpen);
        Assert.True(b.Shows("agent-readonly"));
    });

    [Fact]
    [Trait("AC", "stage.keys")]
    public void AnOpenDropDown_ClosesFirst() => WithAnOpenAgent((b, _) =>
    {
        // The page has none today: one beside what it shows.
        var box = new ComboBox { ItemsSource = (string[])["one", "two"] };
        var place = (Panel)WindowOf(b).Content;
        place.Children.Insert(0, box);
        ViewHost.Drain();
        Assert.True(box.Focus());
        box.IsDropDownOpen = true;
        ViewHost.Drain();

        Assert.True(ViewHost.Press(Key.Escape));

        Assert.False(box.IsDropDownOpen);
        Assert.True(b.Shows("agent-readonly"));
        EscLeaves(b);
    });

    [Theory]
    [InlineData(Key.ImeProcessed, ModifierKeys.None)]
    [InlineData(Key.Escape, ModifierKeys.Shift)]
    [Trait("AC", "stage.keys")]
    public void AnEscOfTheInputMethod_OrWithAModifier_IsNoEsc(Key key, ModifierKeys modifiers) => WithAnOpenAgent((b, _) =>
    {
        ViewHost.Press(key, modifiers);
        Assert.True(b.Shows("agent-readonly"));
    });
}
