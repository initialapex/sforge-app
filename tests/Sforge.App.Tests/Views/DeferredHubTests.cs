using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The cards in the rows over a hub that applies an input only after the press or key that gave it, as the app's does.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class DeferredHubTests
{
    private const string Row1 = "OverviewWorkspace-tools-b1";
    private const string Row2 = "OverviewWorkspace-tools-b2";
    private const string Card1 = "OverviewCard-tools-b1";
    private const string Reason = "DetailPermissionDenyReason-p1";

    private static void Run(Action<InPlaceBench> before, Action<InPlaceBench> test) => InPlaceBench.Run(
        b =>
        {
            AppHub.Defer(b.Hub);
            before(b);
        },
        test);

    private static void TwoCommands(InPlaceBench b)
    {
        b.H.Put(B, new Shop("b1"), new Shop("b2"));
        b.AskCommand(B, "b1", "p1");
        b.AskCommand(B, "b2", "p2");
    }

    // The reason that the chat page has sent.
    private static void TypeInTheChat(InPlaceBench b, params string[] values)
    {
        foreach (var value in values)
        {
            b.Hub.Apply(new DenyReasonSet("p1", value, Now));
        }
    }

    // Lets the hub apply what it has got, and what that makes the cards send. Values that go round without end would hold the
    // test host for as long as the prompt waits, so that ends it.
    private static void ApplyInputs(InPlaceBench b)
    {
        var changes = 0;
        b.Hub.Changed += (_, _) => changes++;
        for (var i = 0; i < 20; i++)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Normal);
        }

        if (changes > 10)
        {
            b.Withdraw("p1");
            Assert.Fail("The cards and the hub send each other the same values without end.");
        }

        ViewHost.Drain();
    }

    /// <summary>What <see cref="AppHub"/> copies: the hub with the context of the app's start.</summary>
    [Fact]
    public void TheHubOfTheApp_AppliesAnInputOfAPress_AfterThePress() => AppResources.Run(() =>
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        var hub = dispatcher.Invoke(() => new ForgeHub(SynchronizationContext.Current), DispatcherPriority.Normal);

        dispatcher.Invoke(
            () =>
            {
                hub.Apply(new RepositoryOpened(A, Now));
                Assert.Null(hub.State.RepositoryPath);
            },
            DispatcherPriority.Input);

        ViewHost.Drain();
        Assert.Equal(A, hub.State.RepositoryPath);
    });

    [Fact]
    public void APick_MovesTheFocusAtOnce_WithUndoOnTheRow() => Run(
        b =>
        {
            b.H.Put(B, new Shop("b1"), new Shop("b2"));
            b.Ask(B, "b1", "q", Scope);
            b.AskCommand(B, "b2", "p2");
        },
        b =>
        {
            b.Click(Row1);
            b.Click("DetailQuestionOption-q-0-1");

            Assert.Equal(Row2, ViewHost.Focused);
            Assert.False(b.Shows(Card1));
            Assert.True(b.Shows("OverviewUndo-tools-b1"));

            b.Click("OverviewUndo-tools-b1");
            b.Pass(10);
            Assert.Empty(b.H.Sessions.Answers);
        });

    [Fact]
    public void AnotherChangeBeforeTheAnswerIsApplied_DoesNotMakeItSomebodyElses() => Run(
        b =>
        {
            b.H.Put(B, new Shop("b1"), new Shop("b2"));
            b.Ask(B, "b1", "q", Scope, Notice);
            b.AskCommand(B, "b2", "p2");
        },
        b =>
        {
            b.Click(Row1);
            b.Click("DetailQuestionOption-q-0-1");
            b.Click("DetailQuestionOption-q-1-0");

            // What another agent wrote stands before the answer in the queue of the hub.
            var resolve = b.H.Sessions.OnAnswer!;
            var other = b.SessionOf(B, "b2");
            b.H.Sessions.OnAnswer = (id, answer) =>
            {
                b.Hub.Apply(new MessageSent(other, "go on", Now));
                resolve(id, answer);
            };
            b.Click("DetailQuestionSend-q");

            Assert.False(b.Shows("OverviewHandled-tools-b1"));
            Assert.Contains("已送出", b.Text("OverviewWorkspaceReason-tools-b1"), StringComparison.Ordinal);
            Assert.Equal(Row2, ViewHost.Focused);
        });

    [Fact]
    public void FastTypingInTheChat_ComesToTheCard_AndIsNotSentBack() => Run(TwoCommands, b =>
    {
        b.Click(Row1);
        b.Click("DetailPermissionDeny-p1");
        List<string> told = [];
        b.Hub.Changed += (_, e) => told.AddRange(e.Changes.OfType<DenyReasonChanged>().Select(_ => e.State.DenyReasons.GetValueOrDefault("p1") ?? string.Empty));

        TypeInTheChat(b, "n", "no", "not");
        ApplyInputs(b);

        Assert.Equal(["n", "no", "not"], told);
        Assert.Equal("not", b.Typed(Reason));
    });

    [Fact]
    public void WhatTheHubTellsLate_DoesNotReplaceNewerTyping() => Run(TwoCommands, b =>
    {
        b.Click(Row1);
        b.Click("DetailPermissionDeny-p1");
        var box = Assert.IsType<TextBox>(b[Reason]);
        List<string> shown = [];
        box.TextChanged += (_, _) => shown.Add(box.Text);

        // Three keys before the hub applies the first.
        box.Text = "n";
        box.Text = "no";
        box.Text = "not";
        ApplyInputs(b);

        Assert.Equal(["n", "no", "not"], shown);
        Assert.Equal("not", b.Hub.State.In(B)!.DenyReasons["p1"]);
    });

    [Fact]
    public void AReasonTypedInTheChat_OpensTheBoxOfACardThatIsThere_AndTakesNoFocus() => Run(TwoCommands, b =>
    {
        b.Click(Row1);
        Assert.False(b.Shows(Reason));

        TypeInTheChat(b, "not now");
        ViewHost.Drain();
        Assert.Equal("not now", b.Typed(Reason));
        Assert.Equal(Row1, ViewHost.Focused);

        // 取消 keeps the text and closes the box, until there is more to show.
        b.Click("DetailPermissionDenyCancel-p1");
        b.AskCommand(B, "b1", "p3");
        Assert.False(b.Shows(Reason));
    });

    [Fact]
    public void AnAnswerThatCameTooLate_IsSaidOnItsCard_NotAlsoOnTheRow() => Run(
        b =>
        {
            b.H.Put(B, new Shop("b1"));
            b.AskCommand(B, "b1", "p1");
            b.AskCommand(B, "b1", "p2");
        },
        b =>
        {
            b.H.Sessions.RefusesAnswers = true;
            b.Click(Row1);
            b.Click("DetailPermissionAllow-p1");

            // The app's sessions tell the hub of the refusal themselves.
            b.Hub.Apply(new PermissionResolved("p1", Now) { Refused = true });
            ViewHost.Drain();

            Assert.True(b.Shows("DetailPermissionClose-p1"));
            Assert.False(b.H.Overview.Workspaces.Single(r => r.AutomationId == Row1).HasSendError);
        });

    [Theory]
    [InlineData("DetailQuestionOther", "q-0", true)]
    [InlineData("DetailQuestionOther", "q-0", false)]
    [InlineData("DetailOpenCardOther", "b1-q1", true)]
    [InlineData("DetailOpenCardOther", "b1-q1", false)]
    public void TheTextOfAnOtherAnswer_KeepsWhatIsTyped(string other, string key, bool isFast) => Run(
        b =>
        {
            b.H.Put(B, new Shop("b1") { Questions = key == "q-0" ? 0 : 1 });
            b.SessionOf(B, "b1");
            ViewHost.Drain();
            if (key == "q-0")
            {
                b.Ask(B, "b1", "q", Scope);
            }
        },
        b =>
        {
            b.Click(Row1);
            b.Click($"{other}-{key}");
            b.Focus($"{other}Text-{key}");
            var box = Assert.IsType<TextBox>(b[$"{other}Text-{key}"]);
            foreach (var letter in "abcd")
            {
                box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, box, letter.ToString()))
                {
                    RoutedEvent = TextCompositionManager.TextInputEvent,
                });
                if (!isFast)
                {
                    ViewHost.Drain();
                }
            }

            ViewHost.Drain();
            Assert.Equal(("abcd", 4), (box.Text, box.CaretIndex));
        });
}
