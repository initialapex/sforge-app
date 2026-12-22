using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The workspaces page as it is drawn: a section per repository in a group, three groups without one.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class WorkspacesViewTests
{
    [Fact]
    [Trait("AC", "workspaces.repo-sections")]
    public void AGroup_DrawsASectionPerRepository_AndACollapsedOneOnlyItsHeader() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        OpenGroup(h);
        h.Put(A, new Shop("same"));
        h.Put(B, new Shop("same", "pr") { Merged = true });
        h.Put(C);
        h.Workspaces.ToggleRepositoryCommand.Execute(h.Workspaces.Repositories[0]);

        var ids = Ids(Show(h));

        string[] shown =
        [
            "WorkspaceRepoToggle-app", "WorkspaceRepoState-app", "WorkspaceRepoToggle-tools", "WorkspaceGroup-tools-waiting", "WorkspaceRow-tools-same",
            "WorkspaceReason-tools-same", "WorkspaceClose-tools-same", "WorkspaceOpen-tools-same", "WorkspaceRepoState-docs", "NewTaskRepoComboBox", "WorkspaceReposToggleAll",
        ];
        Assert.All(shown, id => Assert.Contains(id, ids));
        Assert.DoesNotContain("WorkspaceRow-app-same", ids);
        Assert.DoesNotContain("WorkspaceRepoToggle-docs", ids);
        Assert.Equal(ids.Distinct(), ids);
    });

    [Fact]
    [Trait("AC", "workspaces.single-repo")]
    public void ASingleRepository_DrawsTheThreeGroupsWithTheirIds_AndNoRepository() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        h.Hub.Apply(new Sforge.App.Core.Hub.RepositoryOpened(A, Now));
        h.Put(A, new Shop("decide") { Questions = 1 }, new Shop("idle"));

        var ids = Ids(Show(h));

        string[] shown =
        [
            "WorkspaceGroup-waiting", "WorkspaceGroupTitle-waiting", "WorkspaceGroupCount-idle", "WorkspaceRow-decide", "WorkspaceTitle-decide", "WorkspaceId-decide",
            "WorkspaceType-decide", "WorkspacePhaseBar-decide", "WorkspacePhase-decide", "WorkspaceState-decide", "WorkspaceChat-decide", "WorkspaceOpen-decide",
        ];
        Assert.All(shown, id => Assert.Contains(id, ids));
        Assert.DoesNotContain(ids, id => id.StartsWith("WorkspaceRepo", StringComparison.Ordinal) || id is "NewTaskRepoComboBox");
    });

    // The hub changes many times a minute; the button under the developer's finger must stay the same one.
    [Fact]
    [Trait("AC", "workspaces.repo-sections")]
    public void ARowKeepsItsButtons_WhenTheListIsDerivedAgain() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        OpenGroup(h);
        h.Put(A, new Shop("a-idle"));
        h.Put(B);
        h.Put(C);
        var view = Show(h);
        var before = Button(view, "WorkspaceOpen-app-a-idle");

        h.Put(A, new Shop("a-idle"), new Shop("a-decide") { Questions = 1 });
        Layout(view);

        Assert.Same(before, Button(view, "WorkspaceOpen-app-a-idle"));
    });

    private static void OpenGroup(OneListHarness h)
    {
        h.Open.Open(OneListHarness.Group);
        h.Open.Enter(A);
        h.Hub.Apply(new Sforge.App.Core.Hub.RepositoryOpened(A, Now));
    }

    private static WorkspacesView Show(OneListHarness h)
    {
        var view = new WorkspacesView { DataContext = h.Workspaces };
        Layout(view);
        return view;
    }

    private static void Layout(WorkspacesView view)
    {
        view.Measure(new Size(1100, 6000));
        view.Arrange(new Rect(0, 0, 1100, 6000));
        view.UpdateLayout();
        view.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
    }

    private static Button Button(WorkspacesView view, string id) =>
        Assert.Single(Descendants(view).OfType<Button>(), b => AutomationProperties.GetAutomationId(b) == id);

    private static List<string> Ids(DependencyObject view) =>
        [.. Shown(view).OfType<FrameworkElement>().Select(AutomationProperties.GetAutomationId).Where(id => id.Length > 0)];

    private static IEnumerable<DependencyObject> Shown(DependencyObject root) => Descendants(root, e => e is not UIElement { Visibility: not Visibility.Visible });

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root, Func<DependencyObject, bool>? isIn = null)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (isIn?.Invoke(child) == false)
            {
                continue;
            }

            yield return child;
            foreach (var below in Descendants(child, isIn))
            {
                yield return below;
            }
        }
    }
}
