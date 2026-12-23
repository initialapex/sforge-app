using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.Views;

/// <summary>Where the focus goes from the second button of a row when the keys or an update take it away (overview-keyboard).</summary>
/// <remarks>
/// Runs after the parallel tests: they share the STA thread and the keyboard focus, so another window that opens while this
/// one drains the dispatcher would take the focus.
/// </remarks>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class RowListSecondButtonTests
{
    private const string FirstRow = "OverviewWorkspace-b-b1";
    private const string FirstButton = "OverviewOpenPr-b-b1";
    private const string SecondRow = "OverviewWorkspace-b-b2";

    [Fact]
    public void Right_OnTheSecondButton_GoesToTheNextRow() => OnTheButton((_, _) =>
    {
        Press(Key.Right);
        Assert.Equal(SecondRow, Focused());
    });

    [Fact]
    public void ACardThatWasAnswered_LeavesTheFocusOnItsRow() => OnTheButton((h, _) =>
    {
        // The next question of the same agent is the reason of the row now, without a button.
        h.Hub.Apply(new PermissionResolved("pr", GroupHarness.Now) { Answer = PermissionAnswer.AllowOnce });
        Drain();

        Assert.Null(h.Overview.Workspaces.Single(w => w.AutomationId == FirstRow).OpenPrText);
        Assert.Equal(FirstRow, Focused());
    });

    [Fact]
    public void ARowThatMoves_KeepsTheFocusOnItsButton() => OnTheButton((h, list) =>
    {
        list.Rows = h.Overview.Workspaces.Reverse().ToList();
        Drain();

        Assert.Equal(FirstButton, Focused());
    });

    // b1's agent waits on a PR card and then on a plain question, b2's on a question; the focus is on the PR card's button.
    private static void OnTheButton(Action<GroupHarness, RowList> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new GroupHarness();
        h.Open.Open(GroupHarness.Group);
        h.Open.Enter(GroupHarness.A);
        h.Hub.Apply(new RepositoryOpened(GroupHarness.A, GroupHarness.Now));
        h.Read(GroupHarness.B, [GroupHarness.Ws(GroupHarness.B, "b1", "pr"), GroupHarness.Ws(GroupHarness.B, "b2")]);
        var session = Guid.NewGuid();
        h.Hub.Apply(new AgentSessionOpened(session, "b1", "b1-lead", GroupHarness.Now) { Repository = GroupHarness.B });
        h.Hub.Apply(new PermissionRequested(PrCardAsk(session, "pr"), GroupHarness.Now));
        h.Hub.Apply(new PermissionRequested(Card(session, "q", "範圍", "Which scope?", "小", "大"), GroupHarness.Now));
        var other = Guid.NewGuid();
        h.Hub.Apply(new AgentSessionOpened(other, "b2", "b2-lead", GroupHarness.Now) { Repository = GroupHarness.B });
        h.Hub.Apply(new PermissionRequested(Card(other, "q2", "範圍", "Which scope?", "小", "大"), GroupHarness.Now));
        Assert.Equal([FirstRow, SecondRow], h.Overview.Workspaces.Select(w => w.AutomationId));

        var view = new OverviewView { DataContext = h.Overview };
        using var window = new HwndSource(new HwndSourceParameters("row-list", 1100, 900) { WindowStyle = 0 }) { RootVisual = view };
        view.UpdateLayout();
        Drain();
        var list = (RowList)view.FindName("WorkspaceList");
        Assert.True(list.FocusRow(0));
        Press(Key.Right);
        Assert.Equal(FirstButton, Focused());

        test(h, list);
    });

    private static void Press(Key key)
    {
        var target = Assert.IsAssignableFrom<UIElement>(Keyboard.FocusedElement);
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Drain();
    }

    private static string? Focused() =>
        Keyboard.FocusedElement is DependencyObject element ? AutomationProperties.GetAutomationId(element) : null;

    private static void Drain() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
}

[CollectionDefinition(nameof(KeyboardFocusCollection), DisableParallelization = true)]
public sealed class KeyboardFocusCollection;
