using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>What the layout does to the figures and the words, right after a change and without a resize (stage.look).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageLookTests
{
    private const string Other = "w2";

    private static IEnumerable<T> In<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            foreach (var found in In<T>(child).Prepend(child).OfType<T>())
            {
                yield return found;
            }
        }
    }

    // The words of every figure are in the middle of its place, and the layout cuts none of them.
    private static void AllWordsShow(AppBench b)
    {
        string[] ids = b.Ids("agent-");
        Assert.NotEmpty(ids);
        foreach (var id in ids)
        {
            var figure = b[id];
            foreach (var text in In<TextBlock>(figure).Where(t => t.IsVisible && t.Text.Length > 0 && t.FontSize == 12))
            {
                for (FrameworkElement e = text; e != figure; e = (FrameworkElement)VisualTreeHelper.GetParent(e))
                {
                    Assert.True(LayoutInformation.GetLayoutClip(e) is not { } clip || clip.Bounds.Width >= e.RenderSize.Width - .5, $"{id}: '{text.Text}' is cut.");
                }
            }

            var name = In<TextBlock>(figure).First(t => t.IsVisible && t.FontSize == 12);
            var words = Assert.IsType<StackPanel>(VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(name)));

            // Without the walk, which moves the whole canvas.
            var middle = words.TransformToAncestor(In<Canvas>(figure).First()).TransformBounds(new Rect(words.RenderSize));
            Assert.Equal(figure.ActualWidth / 2, middle.Left + (middle.Width / 2), 1.0);
        }
    }

    // How far to the side the figure looks: 0 for straight ahead.
    private static double SideOf(AppBench b, string id)
    {
        var scene = Assert.Single(In<Viewport3D>(b["agent-" + id]));
        return ((ModelVisual3D)scene.Children[0]).Content.Transform.Value.Transform(new Vector3D(0, 0, 1)).X;
    }

    // The app's lead of another workspace.
    private static (Guid Session, AgentTalk Talk) Lead(AppBench b, string workspace)
    {
        var session = b.Agent(AppBench.A, workspace);
        return (session, new AgentTalk(
            session,
            e =>
            {
                b.Hub.Apply(new ChatEventReceived(e, b.Time.GetUtcNow()));
                ViewHost.Drain();
            },
            b.Time.GetUtcNow));
    }

    [Fact]
    [Trait("AC", "stage.look")]
    public void TheWords_AreWhole_WhenTheNumberOfFiguresChanges() => Run((b, s) =>
    {
        for (var n = 1; n <= 7; n++)
        {
            s.Start("a" + n, "general-purpose", "核心訊息與共用訊息框");
            AllWordsShow(b);
        }

        s.Pass(12);
        AllWordsShow(b);
        for (var n = 1; n <= 6; n++)
        {
            s.End("a" + n);
            b.Pass(TimeSpan.FromSeconds(1));
            AllWordsShow(b);
        }
    });

    [Fact]
    [Trait("AC", "stage.look")]
    public void TheWords_AreWhole_AfterASwitchToAnotherWorkspace() => Run((b, s) =>
    {
        b.Put(AppBench.A, new BenchWork(Id), new BenchWork(Other));
        var (_, other) = Lead(b, Other);
        s.Start("a", "general-purpose", "one");
        foreach (var n in (int[])[1, 2, 3, 4])
        {
            other.Start("o" + n, "general-purpose", "核心訊息", background: true);
        }

        foreach (var id in (string[])[Other, Id, Other])
        {
            b.Click("WorkspaceOpen-" + id);
            AllWordsShow(b);
        }
    });

    [Fact]
    [Trait("AC", "stage.look")]
    public void AFigureThatDoesNotMove_LooksToTheMiddleOfTheStage_AsSoonAsItShows() => Run((b, s) =>
    {
        b.Put(AppBench.A, new BenchWork(Id), new BenchWork(Other), new BenchWork("w3", "pr") { IsMerged = true });
        foreach (var id in (string[])[Other, "w3"])
        {
            var (session, talk) = Lead(b, id);
            talk.Start("a-" + id, "implementer", "one", background: true);
            talk.End("a-" + id);
            b.Pass(TimeSpan.FromSeconds(1));
            b.EndTurn(session, "Not yet.");
        }

        foreach (var id in (string[])[Other, "w3"])
        {
            b.Click("WorkspaceOpen-" + id);
            Assert.True(SideOf(b, "lead") > .3, id);
        }
    });

    // Two workspaces whose stages are the same: each has its figures.
    [Fact]
    [Trait("AC", "stage.look")]
    public void AWorkspaceWithTheSameFigures_HasThemToo() => Run((b, s) =>
    {
        b.Put(AppBench.A, new BenchWork(Id), new BenchWork(Other));
        s.Start("a", "implementer", "one");
        s.End("a");
        var (_, other) = Lead(b, Other);
        other.Start("b", "implementer", "one", background: true);
        other.End("b");
        Assert.True(b.Shows("agent-lead"));

        b.Click("WorkspaceOpen-" + Other);
        Assert.True(b.Shows("agent-lead"));
    });

    // The whole text of the sentence has room in what the window gives it.
    private static void IsWhole(AppBench b, string text)
    {
        var shown = Assert.IsType<TextBlock>(b["status-sentence"]);
        Assert.Contains(text, AppBench.TextOf(shown).Replace("\n", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        var same = new TextBlock { Text = text, FontFamily = shown.FontFamily, FontSize = shown.FontSize, LineHeight = shown.LineHeight, TextWrapping = TextWrapping.Wrap };
        same.Measure(new Size(shown.ActualWidth, double.PositiveInfinity));
        Assert.True(shown.ActualHeight >= same.DesiredSize.Height - .5, $"'{text}' needs {same.DesiredSize.Height}, and has {shown.ActualHeight}.");
    }

    [Fact]
    [Trait("AC", "stage.look")]
    public void InANarrowWindow_WhatRunsIsReadWhole_AndTheLinksStayOnOneLine() => Run(
        (b, s) =>
        {
            s.Start("a", "implementer", "one");
            s.Start("b", "implementer", "two");
            s.Start("c", "implementer", "three");
            b.Resize(800);
            IsWhole(b, "3 個 agent 正在執行");
            Assert.InRange(b.Place("status-agents").Top - b.Place("status-phase").Top, 0, 5);

            s.Pass(9);
            s.Say("a", "here");
            s.Say("b", "here");
            s.Pass(3);
            s.Command("d", "dotnet test");
            IsWhole(b, "3 個 agent、1 個背景指令正在執行");
            Assert.Contains("1 個很久沒動靜", AppBench.TextOf(b["status-sentence"]), StringComparison.Ordinal);
            Assert.InRange(b.Place("status-agents").Top - b.Place("status-phase").Top, 0, 5);
        },
        new BenchWork(Id) { Cases = Cases });

    [Fact]
    [Trait("AC", "stage.look")]
    public void InANarrowWindow_ALongTaskIsCut_ButNotItsTime() => Run((b, s) =>
    {
        s.Start("a", "implementer", string.Concat(Enumerable.Repeat("把訊息框的高度改成跟著內容", 8)));
        s.EndTurn();
        s.Pass(4);
        b.Resize(800);

        var shown = AppBench.TextOf(b["status-sentence"]);
        Assert.Contains("…", shown, StringComparison.Ordinal);
        Assert.Contains("已 4 分鐘", shown, StringComparison.Ordinal);
        Assert.True(b["status-sentence"].ActualHeight < 60);
    });
}
