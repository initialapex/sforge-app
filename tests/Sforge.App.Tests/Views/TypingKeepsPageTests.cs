using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Views;

/// <summary>
/// What did not change stays on the screen as it is. Building it again for every letter made the boxes too slow to type in.
/// </summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class TypingKeepsPageTests
{
    private const string Other = "DetailQuestionOther-q-0";
    private const string OtherText = "DetailQuestionOtherText-q-0";

    // Every call gives new objects with the same content, as each read of the req file does.
    private static ReqView Spec(int done = 4, int open = 0) => Req(
        decisions: [.. Enumerable.Range(1, 6).Select(i => Decision("decision-" + i))],
        cases: [.. Enumerable.Range(1, 6).Select(i => Case("feature.case-" + i, i % 3 == 0 ? "manual" : "auto"))],
        open: [.. Enumerable.Range(1, open).Select(i => Open("q" + i, options: ["yes", "no"]))],
        steps: [.. Enumerable.Range(1, 8).Select(i => Step(i.ToString(System.Globalization.CultureInfo.InvariantCulture), i <= done ? "done" : "todo"))]);

    private static void Read(AppBench b, ReqView req)
    {
        b.Hub.Apply(new DetailsRead("w1", req, null, AppBench.Now));
        ViewHost.Drain();
    }

    // The window of the group with w1 open, whose agent works.
    private static void Run(Action<AppBench, Guid> test, int open = 0) => AppBench.InGroup(
        b =>
        {
            foreach (var repository in (string[])[AppBench.A, AppBench.B, AppBench.C])
            {
                b.Put(repository, new BenchWork("w1"), new BenchWork("w2"));
            }

            Read(b, Spec(open: open));
        },
        b =>
        {
            var session = b.Agent(AppBench.A, "w1");
            b.Click("NavWorkspaces");
            b.Click("WorkspaceOpen-app-w1");
            b.WaitFor("DetailHeader");

            // Each tab was seen once, so that its content is there.
            foreach (var tab in (string[])["Spec", "Checks", "Summary"])
            {
                b.Click("DetailTab-" + tab);
            }

            test(b, session);
        });

    private static void Key(TextBox box, char letter)
    {
        box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, box, letter.ToString()))
        {
            RoutedEvent = TextCompositionManager.TextInputEvent,
        });
        ViewHost.Drain();
    }

    // Everything in the window, shown or not, but what is in the boxes: they draw their own text anew.
    private static HashSet<DependencyObject> Elements(DependencyObject root, params DependencyObject?[] boxes)
    {
        HashSet<DependencyObject> all = [];
        Add(root);
        return all;

        void Add(DependencyObject element)
        {
            if (boxes.Contains(element) || !all.Add(element))
            {
                return;
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            {
                Add(VisualTreeHelper.GetChild(element, i));
            }
        }
    }

    private static void BuildsNothing(DependencyObject inWindow, DependencyObject? box, Action change, DependencyObject? twin = null)
    {
        var window = Window.GetWindow(inWindow)!;
        var before = Elements(window, box, twin);
        change();
        var built = Elements(window, box, twin).Where(e => !before.Contains(e))
            .Select(e => $"{e.GetType().Name} of {(e as FrameworkElement)?.DataContext?.GetType().Name}").ToList();
        Assert.True(built.Count == 0, $"{built.Count} elements were built again: {string.Join(", ", built.Distinct().Take(12))}");
    }

    // The first letter may change what the page says; the next ones say nothing new.
    // The box with the id twin shows the same draft on another tab, so it draws the new text too.
    private static void TypeTwo(AppBench b, string id, string? twin = null)
    {
        b.Focus(id);
        var box = Assert.IsType<TextBox>(b[id]);
        Key(box, 'a');
        // Its tab is hidden, so the bench does not find it.
        var same = twin is null ? null : Assert.Single(
            Elements(Window.GetWindow(box)!).OfType<TextBox>(), t => AutomationProperties.GetAutomationId(t) == twin);
        BuildsNothing(box, box, () => Key(box, 'b'), same);
        Assert.Equal("ab", box.Text);
        Assert.Equal("ab", (same ?? box).Text);
    }

    [Fact]
    [Trait("AC", "typing.keeps-page")]
    public void ALetterInTheOtherAnswer_BuildsNothingElseAgain() => Run((b, session) =>
    {
        b.Ask(session, "q");
        b.Click(Other);

        TypeTwo(b, OtherText);

        Assert.Equal("ab", b.Hub.State.QuestionDrafts["q"].Picks[0].Other);
    });

    [Fact]
    [Trait("AC", "typing.same-cause-boxes")]
    public void ALetterInTheReasonOfADenial_BuildsNothingElseAgain() => Run((b, session) =>
    {
        b.Hub.Apply(new PermissionRequested(InboxHub.Ask(session, "p", "dotnet test", PermissionRisk.Normal), b.Time.GetUtcNow()));
        ViewHost.Drain();
        b.Click("DetailPermissionDeny-p");

        TypeTwo(b, "DetailPermissionDenyReason-p");

        Assert.Equal("ab", b.Hub.State.DenyReasons["p"]);
    });

    [Fact]
    [Trait("AC", "typing.same-cause-boxes")]
    public void ALetterInTheOtherAnswerOfAnOpenEntry_BuildsNothingElseAgain() => Run(
        (b, session) =>
        {
            b.EndTurn(session);
            b.Click("DetailOpenCardOther-w1-q1");

            TypeTwo(b, "DetailOpenCardOtherText-w1-q1", twin: "InboxCardOtherText-w1-q1");

            Assert.Equal("ab", b.Hub.State.Drafts["w1"].Answers["q1"].Other);
        },
        open: 2);

    [Fact]
    [Trait("AC", "detail.unchanged-kept")]
    public void TheSameSpecReadAgain_BuildsNothing_AndANewStepShows() => Run((b, _) =>
    {
        BuildsNothing(b["DetailHeader"], null, () => Read(b, Spec()));

        var before = b.AllText;
        Read(b, Spec(done: 5));
        Assert.NotEqual(before, b.AllText);
    });
}
