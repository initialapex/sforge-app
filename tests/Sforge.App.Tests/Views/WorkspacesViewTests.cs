using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The workspaces page as it is drawn: a section per repository in a group, three groups without one.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class WorkspacesViewTests
{
    [Fact]
    [Trait("AC", "workspaces.repo-sections")]
    public void AGroup_DrawsWhatWaitsAndASectionPerRepository_AndACollapsedOneOnlyItsHeader() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        OpenGroup(h);
        h.Put(A, new Shop("same"));
        h.Put(B, new Shop("same", "pr") { Merged = true }, new Shop("idle"));
        h.Put(C);
        h.Workspaces.ToggleRepositoryCommand.Execute(h.Workspaces.Repositories[0]);

        var ids = Ids(Show(h));

        string[] shown =
        [
            "WorkspaceRepoToggle-app", "WorkspaceRepoCounts-app", "WorkspaceRepoToggle-tools", "WorkspaceGroup-waiting", "WorkspaceRow-tools-same",
            "WorkspaceReason-tools-same", "WorkspaceState-tools-same", "WorkspaceOpen-tools-same", "WorkspaceRow-tools-idle", "WorkspaceRepoState-docs", "WorkspaceReposToggleAll",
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
        h.Hub.Apply(new RepositoryOpened(A, Now));
        h.Put(A, new Shop("decide") { Questions = 1 }, new Shop("idle"));

        var ids = Ids(Show(h));

        string[] shown =
        [
            "WorkspaceGroup-waiting", "WorkspaceGroupTitle-waiting", "WorkspaceGroupCount-idle", "WorkspaceRow-decide", "WorkspaceTitle-decide",
            "WorkspaceReason-decide", "WorkspaceState-decide", "WorkspaceChat-decide", "WorkspaceOpen-decide",
        ];
        Assert.All(shown, id => Assert.Contains(id, ids));
        Assert.All(["decide", "feat"], part => Assert.Contains(part, h.Workspaces.Rows()[0].ToolTipText, StringComparison.Ordinal));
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

    // The list of a window 800 wide.
    [Fact]
    [Trait("AC", "workspaces.repo-sections")]
    public void InTheNarrowList_TheCountIsWhole_AndTheRepositoryAndTheTitleEndInAnEllipsis() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        OpenGroup(h);
        const string Id = "20261222-overview-one-list-of-every-repository";
        h.Put(A, new Shop(Id));
        h.Put(B);
        h.Put(C);
        var view = new WorkspacesView { DataContext = h.Workspaces };
        Layout(view, 248);
        Layout(view, 248);

        var texts = Shown(view).OfType<TextBlock>().ToList();
        AssertDrawnWhole(texts.Single(t => AutomationProperties.GetAutomationId(t) == "WorkspacesCount"));
        var title = texts.Single(t => AutomationProperties.GetAutomationId(t).StartsWith("WorkspaceTitle-", StringComparison.Ordinal));
        Assert.True(title.ActualWidth > 150, $"the title is {title.ActualWidth} wide");
        Assert.Equal(TextTrimming.CharacterEllipsis, title.TextTrimming);
        AssertDrawnWhole(title);
        Assert.All([title.Text, Id], part => Assert.Contains(part, (string)ToolTipOf(title)!, StringComparison.Ordinal));
    });

    // The start page of a window 800 wide.
    [Fact]
    [Trait("AC", "workspaces.repo-sections")]
    public void OnTheNarrowStartPage_TheRepositoryEndsInAnEllipsis_AndItsTooltipHasItWhole() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        OpenGroup(h);
        h.Put(A);
        h.Put(B);
        h.Put(C);
        var view = new HomeView { DataContext = h.Home };
        Layout(view, 700);
        Layout(view, 700);

        var picker = Shown(view).OfType<ComboBox>().Single();
        Assert.Equal("NewTaskRepoComboBox", AutomationProperties.GetAutomationId(picker));
        var repository = Descendants(picker).OfType<TextBlock>().First(t => t.Text == h.Home.NewTaskRepository!.Label);
        Assert.Equal(TextTrimming.CharacterEllipsis, repository.TextTrimming);
        AssertDrawnWhole(repository);
        Assert.Equal(repository.Text, picker.ToolTip);
        var box = Shown(view).OfType<TextBox>().Single(t => AutomationProperties.GetAutomationId(t) == "NewTaskBox");
        Assert.Equal(h.Home.NewTaskPlaceholder, box.ToolTip);
    });

    [Fact]
    [Trait("AC", "workspaces.repo-sections")]
    public void InTheNarrowList_TheHeaderShowsTheWholeName_CurrentAndEveryCount() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        OpenGroup(h);
        h.Put(A, new Shop("a-decide") { Questions = 1 }, new Shop("a-run") { Activity = AgentActivity.Running }, new Shop("a-idle"));
        h.Put(B);
        h.Put(C);
        var view = new WorkspacesView { DataContext = h.Workspaces };
        Layout(view, 248);
        Layout(view, 248);

        h.Workspaces.ToggleRepositoryCommand.Execute(h.Workspaces.Repositories[0]);
        Layout(view, 248);
        var section = h.Workspaces.Repositories[0];
        var texts = Descendants(Button(view, "WorkspaceRepoToggle-app")).OfType<TextBlock>().ToList();
        foreach (var expected in (string?[])[section.Key, section.CurrentText, section.StateText, section.CountsText])
        {
            var text = texts.Single(t => t.Text == expected);
            AssertDrawnWhole(text);
            Assert.True(text.ActualWidth >= FullWidth(text) - 0.5, $"{expected} is {text.ActualWidth} of {FullWidth(text)} wide");
        }

        var name = texts.Single(t => t.Text == section.Key);
        Assert.Equal((TextTrimming.CharacterEllipsis, section.Path), (name.TextTrimming, name.ToolTip));
    });

    [Fact]
    [Trait("AC", "workspaces.finished-group")]
    public void TheSearchBoxHasTheWholeLine() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        OpenGroup(h);
        h.Workspaces.ShowFinished = true;
        var view = new WorkspacesView { DataContext = h.Workspaces };
        Layout(view, 248);
        Layout(view, 248);

        var box = Shown(view).OfType<TextBox>().Single(t => AutomationProperties.GetAutomationId(t) == "FinishedSearch");
        Assert.Equal((219, (object)h.Workspaces.SearchPlaceholder), (Math.Round(box.ActualWidth), box.ToolTip));

        Layout(view);
        Assert.Equal(271, Math.Round(box.ActualWidth));
    });

    // Every kind of row at once: a text is whole, or it ends in an ellipsis and its tooltip has the rest.
    [Theory]
    [InlineData(AppLocale.TraditionalChinese)]
    [InlineData(AppLocale.English)]
    [Trait("AC", "workspaces.repo-sections")]
    public void AtNoWidth_IsATextCutWithoutAWayToReadIt(AppLocale locale) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        const string Long = @"C:\work\firmware-of-the-probe-and-its-bootloader";
        const string Broken = @"C:\work\docs-site-and-manuals";
        using var h = new OneListHarness();
        h.Files.Directories.Add(Long);
        h.Archives.Tasks[A] = [Finished("20261220-merged", "merged"), Finished("20261220-dropped", "abandoned")];
        h.Archives.Tasks[Long] = [Finished("20261220-overview-one-list", "merged")];
        h.Open.Open(OneListHarness.Group with { Folders = [A, Long, C, Broken] });
        h.Open.Enter(A);
        h.Hub.Apply(new RepositoryOpened(A, Now));
        Shop[] shops =
        [
            new("20261220-decide") { Questions = 2 }, new("20261220-fail"), new("20261220-merged", "pr") { Merged = true },
            new("20261220-run") { Activity = AgentActivity.Running, At = Now }, new("20261220-idle"),
        ];
        h.Put(A, shops);
        h.Put(Long, shops);
        h.Put(C);
        h.Break(Broken, "The folder was not found");
        h.Fail(h.Agent(A, "20261220-fail"));
        h.EndTurn(h.Chat(A, "Add an option", newTask: true));
        h.Fail(h.Chat(Long, "Write the manual", newTask: true));
        var page = new WorkspacesViewModel(
            h.Hub, new FakeWorkspaceSource(), new Localizer(locale), h.Time, null, null, h.Archives, h.Open, files: h.Files);
        var view = new WorkspacesView { DataContext = page };

        double[] widths = [248, 300];
        var active = CutAt(view, widths);
        page.ShowFinished = true;
        var finished = CutAt(view, widths);
        Assert.Equal(3, page.FinishedGroups.Sum(g => g.Rows.Count));

        string[] cut = [.. active, .. finished];
        Assert.True(cut.Length == 0, string.Join("\n", cut));
    });

    private static List<string> CutAt(UserControl view, double[] widths) =>
        [.. widths.SelectMany(width =>
        {
            Layout(view, width);
            Layout(view, width);
            return Cut(view).Select(text => $"{view.GetType().Name} {width}: {text}");
        })];

    private static ArchivedTask Finished(string id, string result) =>
        new(id, "Finished " + id[9..], "refactor", result, Now.AddHours(-2), Now.AddHours(-1), "the customer keeps the zip and the old installer", null, "feat/" + id);

    // The hint of an empty box and the text of the repository picker have the tooltip of their control.
    private static List<string> Cut(UserControl view)
    {
        List<string> cut = [];
        foreach (var text in Descendants(view, e => e is not UIElement { Visibility: not Visibility.Visible } and not TextBox and not ComboBox).OfType<TextBlock>())
        {
            var isShort = text.TextWrapping == TextWrapping.NoWrap && text.Text.Length > 0 && text.ActualWidth < FullWidth(text) - 0.5;
            var isReadable = text.TextTrimming == TextTrimming.CharacterEllipsis && text.ActualWidth > 40 && ToolTipOf(text) is not null;
            if (ClippedAt(text) is { } edge)
            {
                cut.Add($"'{text.Text}' {edge}");
            }
            else if (isShort && !isReadable)
            {
                cut.Add($"'{text.Text}' is {text.ActualWidth:0} of {FullWidth(text):0} wide");
            }
        }

        return cut;
    }

    private static object? ToolTipOf(DependencyObject? at)
    {
        for (; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is FrameworkElement { ToolTip: { } tip })
            {
                return tip;
            }
        }

        return null;
    }

    private static double FullWidth(TextBlock text)
    {
        var whole = new TextBlock { Text = text.Text, FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight };
        whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return whole.DesiredSize.Width;
    }

    // Nothing around the text cuts it; its own ellipsis may.
    private static void AssertDrawnWhole(TextBlock text) => Assert.Null(ClippedAt(text));

    private static string? ClippedAt(TextBlock text)
    {
        for (DependencyObject? at = text; at is not null and not ScrollContentPresenter; at = VisualTreeHelper.GetParent(at))
        {
            if (at is FrameworkElement element && System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(element) is { } clip)
            {
                var right = text.TranslatePoint(new Point(text.ActualWidth, 0), element).X;
                if (right > clip.Bounds.Right + 0.5)
                {
                    return $"ends at {right:0}, {element.GetType().Name} is cut at {clip.Bounds.Right:0}";
                }
            }
        }

        return null;
    }

    private static void OpenGroup(OneListHarness h)
    {
        h.Open.Open(OneListHarness.Group);
        h.Open.Enter(A);
        h.Hub.Apply(new RepositoryOpened(A, Now));
    }

    private static WorkspacesView Show(OneListHarness h)
    {
        var view = new WorkspacesView { DataContext = h.Workspaces };
        Layout(view);
        return view;
    }

    // The list is 248 wide in a small window, else 300.
    private static void Layout(UserControl view, double width = 300)
    {
        view.ApplyTemplate();
        Descendants(view).OfType<GroupBox>().SingleOrDefault(p => AutomationProperties.GetAutomationId(p) == "WorkspacesListPane")?.Width = width;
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
