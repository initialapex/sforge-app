using System.Windows.Controls;
using System.Windows.Input;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>What has the focus in the block may go at any time: the focus then stays in the block, where Tab and the arrows go on.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageKeepFocusTests
{
    private const string Sentence = "status-sentence";

    private static void With(bool isMotionOn, Action<AppBench, StageScene> test) => Run(test, before: b => b.Motion.AnimationsEnabled = isMotionOn);

    private static void EscGoesBack(AppBench b)
    {
        Assert.True(b.Shows("agent-readonly"));
        b.Shortcut(Key.Escape);
        b.WaitForRightChat(AppBench.TalkOf(AppBench.A, Id));
        Assert.False(b.Shows("agent-readonly"));
    }

    private static void ThreeWithTheMiddleOneOpen(AppBench b, StageScene s)
    {
        s.Start("a1", "implementer", "one");
        s.Start("a2", "implementer", "two");
        s.Start("a3", "implementer", "three");
        s.Say("a2", "It works.");
        s.Pass(.1);
        b.Click("agent-a2");
        b.WaitForRightChat("It works.");
        Assert.Equal("agent-a2", AppBench.Focused);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "stage.keys")]
    public void AnAgentThatEnds_LeavesTheFocusToItsNeighbour_AndEscGoesBack(bool isMotionOn) => With(isMotionOn, (b, s) =>
    {
        ThreeWithTheMiddleOneOpen(b, s);

        s.End("a2");
        Assert.Equal("agent-a3", AppBench.Focused);

        // The figure has walked out.
        s.Pass(.1);
        Assert.Equal("agent-a3", AppBench.Focused);
        EscGoesBack(b);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "stage.keys")]
    public void TheLastFigure_LeavesTheFocusToTheSentence(bool isMotionOn) => AppBench.Alone(
        b =>
        {
            b.Motion.AnimationsEnabled = isMotionOn;
            b.Put(AppBench.A, new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Running)] });
            b.Hub.Apply(new TranscriptRead(Ui, new TranscriptPart([Wrote(new UserText(Guid.Parse(Ui), "mockup v5"))], true, false), AppBench.Now));
        },
        b =>
        {
            b.Click("NavWorkspaces");
            b.Click("WorkspaceOpen-" + Id);
            b.WaitFor("agent-" + Ui);
            b.Click("agent-" + Ui);
            b.WaitFor("agent-readonly");

            b.Put(AppBench.A, new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Idle)] });
            b.Pass(TimeSpan.FromSeconds(3));

            Assert.False(b.Shows("agent-" + Ui));
            Assert.Equal(Sentence, AppBench.Focused);
            b.Shortcut(Key.Escape);
            Assert.False(b.Shows("agent-readonly"));

            // Tab goes on in the block, not from the top of the window.
            Assert.True(((System.Windows.UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)));
            Assert.Equal("status-figures", AppBench.Focused);
        });

    [Fact]
    [Trait("AC", "stage.keys")]
    public void ARowOfTheList_KeepsTheFocusWhenItsAgentEnds_AndLeavesItToTheSentenceWithTheList() => With(true, (b, s) =>
    {
        ThreeWithTheMiddleOneOpen(b, s);
        b.Click("status-agents");
        b.Focus("agent-a2");

        s.End("a2");
        Assert.Equal("agent-a2", AppBench.Focused);

        // Folded, the rows show only while several work.
        b.Click("status-agents");
        b.Click("status-figures");
        b.Focus("agent-a1");
        s.End("a1");
        Assert.Equal(Sentence, AppBench.Focused);
        EscGoesBack(b);
    });

    [Fact]
    [Trait("AC", "stage.keys")]
    public void AStageWithoutRoom_LeavesTheFocusToTheSentence() => With(true, (b, s) =>
    {
        ThreeWithTheMiddleOneOpen(b, s);

        b.ResizeRight(430);

        Assert.False(b.Shows("status-stage"));
        Assert.Equal(Sentence, AppBench.Focused);
        EscGoesBack(b);
    });

    [Fact]
    [Trait("AC", "stage.keys")]
    [Trait("AC", "stage.dense-tabs")]
    public void ATabWithTheLowStage_LeavesTheFocusOnTheFigure() => Run(
        (b, s) =>
        {
            s.Start("a1", "implementer", "one");
            s.Start("a2", "implementer", "two");
            b.Focus("agent-a2");

            Assert.IsType<RadioButton>(b["DetailTab-Spec"]).IsChecked = true;
            ViewHost.Drain();

            Assert.True(b.Shows("status-stage"));
            Assert.Equal("agent-a2", AppBench.Focused);
        },
        before: b => b.Motion.AnimationsEnabled = true);

    [Fact]
    [Trait("AC", "stage.keys")]
    public void AFocusOutsideTheBlock_StaysWhenAFigureGoes() => With(true, (b, s) =>
    {
        ThreeWithTheMiddleOneOpen(b, s);
        foreach (var id in new[] { "agent-back", "WorkspaceOpen-" + Id })
        {
            b.Focus(id);
            s.End(id == "agent-back" ? "a2" : "a3");
            s.Pass(.1);
            Assert.Equal(id, AppBench.Focused);
        }

        b.Focus("agent-a1");
        EscGoesBack(b);
        b.Focus("chat-composer");
        s.End("a1");
        b.ResizeRight(430);
        Assert.Equal("chat-composer", AppBench.Focused);
    });
}
