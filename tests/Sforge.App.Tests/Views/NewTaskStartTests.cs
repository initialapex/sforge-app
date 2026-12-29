using System.Windows.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>What the start page does around a start that fails, and where another try goes.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class NewTaskStartTests
{
    private const string Request = "Add a dark mode";

    private static void FailIn(AppBench b, string repository)
    {
        b.StartError = new InvalidOperationException("claude is gone");
        b.WaitFor("HomePage");
        b.Pick("NewTaskRepoComboBox", repository);
        b.Type("NewTaskBox", Request);
        b.Click("NewTaskStart");
        b.WaitFor("NewTaskError");
    }

    [Fact]
    [Trait("AC", "workspaces.pending")]
    public void AFailedNewTaskOfAnotherRepository_IsTriedAgainInThatRepository() => InGroup(_ => { }, b =>
    {
        FailIn(b, "tools");
        Assert.Equal("app", b.Repository);
        b.StartError = null;
        b.Click("NavWorkspaces");

        b.Click($"PendingTitle-tools-{Assert.Single(b.Claudes).SessionId:D}");
        b.WaitForRightChat(Request);
        b.FromRightChat(new RetryMessage(b.RightChat.Header!.Conversation!));

        Until(() => b.Claudes.Count == 2, "The second start");
        Assert.Equal([B, B], b.Claudes.Select(c => c.Spec.WorkingDirectory));
        Assert.Equal("tools", b.Repository);
    });

    [Fact]
    [Trait("AC", "home.start-failed")]
    public void AfterAFailure_TheBoxHasTheFocus_AndTheReasonStandsForTheHintUntilTheTextIsGone() => InGroup(_ => { }, b =>
    {
        Assert.True(b.Shows("NewTaskHint"));
        FailIn(b, "tools");

        Assert.Equal("NewTaskBox", Focused);
        Assert.False(b.Shows("NewTaskHint"));
        Assert.Contains("tools", b.Text("NewTaskRepoComboBox"), StringComparison.Ordinal);

        b.Click("NavNotes");
        b.Click("NewTaskButton");
        Assert.Contains("claude is gone", b.Text("NewTaskError"), StringComparison.Ordinal);

        b.Type("NewTaskBox", string.Empty);
        Assert.False(b.Shows("NewTaskError"));
        Assert.True(b.Shows("NewTaskHint"));
    });

    [Fact]
    [Trait("AC", "home.start")]
    public void TheRowOfTheStartedTask_IsInSight_BelowManyThatWait() => Alone(
        b => b.Put(A, [.. Enumerable.Range(1, 20).Select(i => new BenchWork($"w{i:00}", "pr") { IsMerged = true })]),
        b =>
        {
            b.WaitFor("HomePage");
            b.Type("NewTaskBox", Request);
            b.Click("NewTaskStart");
            b.WaitForRightChat(Request);

            var row = $"PendingRow-{Assert.Single(b.Claudes).SessionId:D}";
            Assert.True(b.IsSelected(row));
            var (at, list) = (b.Place(row), b.Place("WorkspacesListPane"));
            Assert.True(at.Top > list.Top && at.Bottom <= list.Bottom + 1, $"{at} is not in {list}.");
        });

    [Fact]
    [Trait("AC", "workspaces.next-waiting")]
    public void TheRowThatF8Opens_IsInSight() => Alone(
        b => b.Put(A, [.. Enumerable.Range(1, 20).Select(i => new BenchWork($"w{i:00}", "pr") { IsMerged = true })]),
        b =>
        {
            b.Click("NavWorkspaces");
            for (var i = 0; i < 15; i++)
            {
                b.Shortcut(Key.F8);
            }

            var row = Enumerable.Range(1, 20).Select(i => $"WorkspaceRow-w{i:00}").Single(b.IsSelected);
            var (at, list) = (b.Place(row), b.Place("WorkspacesListPane"));
            Assert.True(at.Top > list.Top && at.Bottom <= list.Bottom + 1, $"{at} is not in {list}.");
        });

    [Fact]
    [Trait("AC", "home.start")]
    public void AStartInACollapsedSection_ExpandsIt_AndOnlyThen() => InGroup(b => b.Put(B, new BenchWork("w1")), b =>
    {
        b.Click("NavWorkspaces");
        b.Click("WorkspaceRepoToggle-tools");
        Assert.False(b.Shows("WorkspaceRow-tools-w1"));

        b.Click("NewTaskButton");
        b.Pick("NewTaskRepoComboBox", "tools");
        b.Type("NewTaskBox", Request);
        b.Click("NewTaskStart");
        b.WaitForRightChat(Request);
        var row = $"PendingRow-tools-{Assert.Single(b.Claudes).SessionId:D}";
        Assert.True(b.IsSelected(row));

        // The developer may collapse it again, whatever the agent does.
        b.Click("WorkspaceRepoToggle-tools");
        b.Link(B, b.Claudes[0].SessionId, "w9");
        Assert.False(b.Shows("WorkspaceRow-tools-w9"));
    });

    [Fact]
    [Trait("AC", "workspaces.next-waiting")]
    public void WhatWaitsAboveACollapsedSection_LeavesItCollapsed() => InGroup(b => b.Put(A, new BenchWork("w1"), new BenchWork("w2")), b =>
    {
        b.AskIn(A, "w1", "q1");
        b.Click("NavWorkspaces");
        b.Click("WorkspaceRepoToggle-app");

        b.Shortcut(Key.F8);

        Assert.True(b.IsSelected("WorkspaceRow-app-w1"));
        Assert.False(b.Shows("WorkspaceRow-app-w2"));
    });

    [Theory]
    [InlineData("")]
    [InlineData("app-")]
    [InlineData("tools-")]
    [Trait("AC", "issues.start")]
    public void AnIssueWhoseStartEndsAfterTheDeveloperWentOn_LeavesThemWhereTheyAre(string repository)
    {
        void Issues(AppBench b)
        {
            b.Issues.Set(A, (1, "Crash on start", Now));
            b.Issues.Set(B, (1, "Slow list", Now));
        }

        void Test(AppBench b)
        {
            var gate = new TaskCompletionSource();
            b.Hub.Changed += (_, _) => b.Claudes.ForEach(c => c.NextGate = gate);
            b.Click("NavIssues");
            b.WaitFor($"IssueRow-{repository}1");
            b.Click($"IssueStart-{repository}1");
            b.Click("NavNotes");

            gate.SetResult();
            ViewHost.Drain();

            Assert.True(b.IsSelected("NavNotes"));
            Assert.Equal("app", b.Repository);
            b.Click("NavWorkspaces");
            Assert.True(b.Shows($"PendingRow-{repository}{Assert.Single(b.Claudes).SessionId:D}"));
        }

        if (repository.Length == 0)
        {
            Alone(Issues, Test);
        }
        else
        {
            InGroup(Issues, Test);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("app")]
    [InlineData("tools")]
    [Trait("AC", "home.start")]
    public void AStartThatEndsAfterTheDeveloperWentOn_LeavesThemWhereTheyAre(string? repository)
    {
        void Test(AppBench b)
        {
            var gate = new TaskCompletionSource();
            b.Hub.Changed += (_, _) => b.Claudes.ForEach(c => c.NextGate = gate);
            b.WaitFor("HomePage");
            if (repository is not null)
            {
                b.Pick("NewTaskRepoComboBox", repository);
            }

            b.Type("NewTaskBox", Request);
            b.Click("NewTaskStart");
            Assert.False(b.IsEnabled("NewTaskBox"));
            b.Click("NavNotes");

            gate.SetResult();
            ViewHost.Drain();

            Assert.True(b.IsSelected("NavNotes"));
            Assert.Equal("app", b.Repository);
            b.Click("NavWorkspaces");
            Assert.True(b.Shows($"PendingRow-{(repository is null ? string.Empty : repository + "-")}{Assert.Single(b.Claudes).SessionId:D}"));
            b.Click("NewTaskButton");
            Assert.Equal(string.Empty, b.Typed("NewTaskBox"));
        }

        if (repository is null)
        {
            Alone(_ => { }, Test);
        }
        else
        {
            InGroup(_ => { }, Test);
        }
    }
}
