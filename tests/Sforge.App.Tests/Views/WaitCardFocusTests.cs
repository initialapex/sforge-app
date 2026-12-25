using System.Windows;
using System.Windows.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.Views;

/// <summary>Where the focus goes on the card of what waits, when the developer opens it and when it comes by itself (focus-map, risky-focus).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class WaitCardFocusTests
{
    private const string Title = "DetailWaitCardTitleText";
    private const string Line = "DetailWaitLineButton";

    [Theory]
    [InlineData(PermissionRisk.Normal)]
    [InlineData(PermissionRisk.Risky)]
    [InlineData(PermissionRisk.Unchecked)]
    public void AnOpenedPermission_HasTheFocusOnDeny_SoAnotherEnterAllowsNothing(PermissionRisk risk) => Run(b =>
    {
        b.Select(DetailTab.Spec);
        b.AskCommand("p", risk);

        b.Click("DetailWaitLineButton");

        Assert.Equal("DetailPermissionDeny-p", ViewHost.Focused);
        ViewHost.Press(Key.Enter);
        Assert.Empty(b.Agents.Answers);
    });

    // The receipt had the focus, and goes with the banner when the agent asks again.
    [Theory]
    [InlineData(DetailTab.Summary, Title)]
    [InlineData(DetailTab.Spec, Line)]
    public void AQuestionThatTakesThePlaceOfTheReceipt_TakesItsFocus_AndEnterAnswersNothing(DetailTab tab, string expected) => Run(b =>
    {
        b.Select(tab);
        b.Ask("q", Scope);
        Open(b, tab);
        b["DetailQuestionOption-q-0-0"].Focus();
        ViewHost.Press(Key.Enter);
        ViewHost.Press(Key.Enter, ModifierKeys.Control);
        Assert.Equal("DetailQuestionAnswered-q", ViewHost.Focused);

        b.Ask("r", Notice);

        AssertTakesNoAnswer(b, expected);
        Assert.Empty(b.Hub.State.QuestionDrafts);
    });

    // The title of the banner had the focus.
    [Theory]
    [InlineData(DetailTab.Summary, Title, PermissionRisk.Normal)]
    [InlineData(DetailTab.Summary, Title, PermissionRisk.Risky)]
    [InlineData(DetailTab.Spec, Line, PermissionRisk.Normal)]
    [InlineData(DetailTab.Spec, Line, PermissionRisk.Risky)]
    public void APermissionThatTakesThePlaceOfTheBanner_TakesItsFocus_AndEnterAllowsNothing(DetailTab tab, string expected, PermissionRisk risk) => Run(b =>
    {
        b.Select(tab);
        b.AskCommand("p");
        Open(b, tab);
        b["DetailPermissionAllow-p"].Focus();
        ViewHost.Press(Key.Enter);
        Assert.Equal("NowText", ViewHost.Focused);

        b.AskCommand("r", risk);

        AssertTakesNoAnswer(b, expected);
    });

    [Fact]
    public void WhatComes_LeavesAFocusOutsideTheBanner() => Run(
        b =>
        {
            b.Select(DetailTab.Spec);
            b.AskCommand("p");
            b.Click(Line);
            b["DetailPermissionAllow-p"].Focus();
            ViewHost.Press(Key.Enter);
            b.Click("ReviewSubmit");
            b["ReviewOverallComment"].Focus();

            b.Ask("q", Scope);

            Assert.True(b.Shows(Line));
            Assert.Equal("ReviewOverallComment", ViewHost.Focused);
        },
        WaitCardTests.WithDraftComment);

    // The hidden link of a PR card was a stop between two questions, and the arrows went from there to the first question.
    [Fact]
    public void TabFromTheFirstQuestion_GoesToAnOptionOfTheSecond_AndTheArrowsStayThere() => Run(b =>
    {
        b.Ask("q", Scope, Notice);
        b["DetailQuestionOther-q-0"].Focus();

        ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));

        Assert.Equal("DetailQuestionOption-q-1-0", ViewHost.Focused);
        ViewHost.Press(Key.Down);
        Assert.Equal("DetailQuestionOption-q-1-1", ViewHost.Focused);
    });

    // refused-card.
    [Fact]
    public void APermissionThatWasCancelled_IsOneLineAboveWhatWaits_AndIsNotCounted_UntilItIsClosed() => Run(b =>
    {
        b.AskCommand("p");
        b.Ask("q", Scope);
        Assert.Equal("另有 1 件", b.Text("DetailWaitCardMoreText"));

        b.Hub.Apply(new PermissionResolved("p", b.Time) { Refused = true });
        b.Pass(0.5);

        Assert.True(b.IsInCard("DetailQuestion-q"));
        Assert.False(b.Shows("DetailWaitCardMoreText"));
        Assert.False(b.Shows("DetailPermission-p"));
        Assert.True(b.Top("DetailCancelledToggle-p") < b.Top("DetailWaitCard"));

        b.Click("DetailCancelledToggle-p");
        b.Pass(0.5);
        Assert.False(b.Shows("DetailPermissionAllow-p"));
        b.Click("DetailPermissionClose-p");

        Assert.False(b.Shows("DetailCancelledToggle-p"));
        Assert.False(b.Shows("DetailPermission-p"));
        Assert.True(b.IsInCard("DetailQuestion-q"));
        Assert.Empty(b.Agents.Answers);
    });

    // refused-card.
    [Fact]
    public void APermissionThatWasCancelled_WithNothingElse_DoesNotWait() => Run(b =>
    {
        b.AskCommand("p");
        b.Hub.Apply(new PermissionResolved("p", b.Time) { Refused = true });
        b.Pass(0.5);

        Assert.False(b.Shows("DetailWaitCard"));
        Assert.True(b.Shows("DetailPermission-p"));
        Assert.NotEqual(BannerState.Waiting, b.Page.Banner!.State);
    });

    private static void Run(Action<OneCardBench> test, Action<OneCardBench>? before = null) => OneCardBench.Run(() => new OneCardBench(), before, test);

    private static void Open(OneCardBench b, DetailTab tab)
    {
        if (tab != DetailTab.Summary)
        {
            b.Click(Line);
        }
    }

    // Enter on the line opens the card, and does nothing on the title.
    private static void AssertTakesNoAnswer(OneCardBench b, string expected)
    {
        Assert.Equal(expected, ViewHost.Focused);
        var answered = b.Agents.Answers.Count;
        ViewHost.Press(Key.Enter);
        b.Pass(10);
        Assert.Equal(answered, b.Agents.Answers.Count);
        Assert.True(b.Shows("DetailWaitCard"));
    }
}
