using System.Windows.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>A row says what waits; its page has the card, whose answer goes to the row's repository.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class RowAndPageTests
{
    // ---------- answer-in-place.right-target ----------

    // The workspace "same" in the current repository app and in tools, with the same matter.
    private static void Both(PagesBench b, Shop shop)
    {
        b.H.Put(A, shop with { Id = "same" });
        b.H.Put(B, shop with { Id = "same" });
    }

    [Fact]
    [Trait("AC", "answer-in-place.right-target")]
    public void AnAnswer_ReachesTheSessionOfTheRowsRepository() => PagesBench.Run(
        b =>
        {
            Both(b, new Shop("same"));
            b.Ask(A, "same", "a", Scope, Notice);
            b.Ask(B, "same", "b", Scope, Notice);
        },
        b =>
        {
            b.Open("WorkspaceOpen-tools-same");
            b.Click("DetailQuestionOption-b-0-1");
            Assert.False(b.Hub.State.In(A)!.QuestionDrafts.ContainsKey("a"));
            b.Click("DetailQuestionOption-b-1-0");
            b.Click("DetailQuestionSend-b");

            Assert.Equal(["b"], b.H.Sessions.Answers.Select(a => a.RequestId));
            Assert.True(b.Row("app-same").IsWaiting);
        });

    [Fact]
    [Trait("AC", "answer-in-place.right-target")]
    public void OpenEntriesAndManualChecks_GoToTheRowsRepository() => PagesBench.Run(
        b =>
        {
            Both(b, new Shop("same", "verify") { Questions = 1, ManualCases = 1 });
            b.SessionOf(A, "same");
            b.SessionOf(B, "same");
        },
        b =>
        {
            b.Open("WorkspaceOpen-tools-same");
            b.H.Detail.SelectedTab = DetailTab.Summary;
            ViewHost.Drain();
            b.Click("DetailOpenCardOption-same-q1-1");
            b.Click("DetailWaitCardSendButton");
            Assert.Equal([B], b.H.Talks.SentIn);
            Assert.False(b.Hub.State.In(A)!.Drafts.ContainsKey("same"));

            b.H.Detail.SelectedTab = DetailTab.Checks;
            b.Pass(1);
            b.Click("CheckPass-m1");
            b.Pass(5);
            var call = Assert.Single(b.H.Recorder.Calls);
            Assert.Equal((B, B + @"\.claude\worktrees\same"), (call.Repository, call.Worktree));
        });

    [Fact]
    [Trait("AC", "answer-in-place.right-target")]
    public void ARestart_IsOfTheRowsAgent()
    {
        var failed = Guid.Empty;
        PagesBench.Run(
            b =>
            {
                Both(b, new Shop("same"));
                b.H.Fail(b.SessionOf(A, "same"));
                b.H.Fail(failed = b.SessionOf(B, "same"));
            },
            b =>
            {
                b.Click("WorkspaceRestart-tools-same");

                Assert.Equal([failed], b.H.Sessions.Restarts);
                Assert.Equal(A, b.H.Window.RepositoryPath);
            });
    }

    [Fact]
    [Trait("AC", "answer-in-place.right-target")]
    public void ARequestOfAnotherWorkspace_IsNotAnswered_AndTheRowSaysSo() => PagesBench.Run(
        b =>
        {
            Both(b, new Shop("same"));
            b.AskCommand(A, "same", "a");
            b.AskCommand(B, "same", "b");
        },
        b =>
        {
            var error = b.H.Waits!.Answer(new WaitAddress(B, "same"), "a", PermissionAnswer.AllowOnce);
            ViewHost.Drain();

            Assert.False(string.IsNullOrEmpty(error));
            Assert.Empty(b.H.Sessions.Answers);
            Assert.True(b.Row("tools-same").HasSendError);
            Assert.False(b.Row("app-same").HasSendError);

            Assert.Null(b.H.Waits.Answer(new WaitAddress(B, "same"), "b", PermissionAnswer.AllowOnce));
            Assert.Equal(["b"], b.H.Sessions.Answers.Select(a => a.RequestId));
        });

    // ---------- answer-in-place.no-blind-allow ----------

    private static void NormalAndRisky(PagesBench b)
    {
        b.H.Put(B, new Shop("b1"), new Shop("b2"));
        b.AskCommand(B, "b1", "p1");
        b.AskCommand(B, "b2", "p2", PermissionRisk.Risky, "git push --force origin feat/x", new GuardFinding("git-push-force", "Force push rewrites history."));
    }

    [Theory]
    [Trait("AC", "answer-in-place.no-blind-allow")]
    [InlineData("tools-b1")]
    [InlineData("tools-b2")]
    public void ARow_HasNoAllow_AndTwoEntersAllowNothing(string key) => PagesBench.Run(NormalAndRisky, b =>
    {
        Assert.False(b.Shows("DetailPermissionAllow-p1"));
        Assert.False(b.Shows("DetailPermissionAllow-p2"));
        Assert.DoesNotContain("允許一次", b.Text("WorkspaceRow-" + key), StringComparison.Ordinal);

        b.Enter("WorkspaceSurface-" + key);
        ViewHost.Press(Key.Enter);
        Assert.Empty(b.H.Sessions.Answers);
    });

    [Fact]
    [Trait("AC", "answer-in-place.no-blind-allow")]
    public void ARiskyCommand_ShowsAllOfIt_AndDenyIsTheMainButton() => PagesBench.Run(NormalAndRisky, b =>
    {
        b.Open("WorkspaceOpen-tools-b2");

        Assert.Contains("git push --force origin feat/x", b.Text("DetailPermissionCommand-p2"), StringComparison.Ordinal);
        Assert.Contains("Force push rewrites history.", b.Text("DetailPermissionReason-p2"), StringComparison.Ordinal);
        var prompt = Assert.IsType<PermissionItemViewModel>(b["DetailPermission-p2"].DataContext);
        Assert.Equal((false, true), (prompt.IsAllowDefault, prompt.IsDenyDefault));
    });

    // ---------- answer-in-place.paused ----------

    [Fact]
    [Trait("AC", "answer-in-place.paused")]
    public void AnAgentThatStopped_TakesAReply_AndCountsAsNothingThatWaits() => PagesBench.Run(
        b =>
        {
            b.H.Put(A, new Shop("a1"));
            b.H.Put(B, new Shop("b1"));
            b.AskCommand(A, "a1", "p");
            b.Stop(B, "b1", string.Join('\n', Enumerable.Range(1, 8).Select(i => "Line " + i)));
        },
        b =>
        {
            Assert.Equal((true, false), (b.Row("app-a1").IsWaiting, b.Row("tools-b1").IsWaiting));

            b.Open("WorkspaceOpen-tools-b1");
            Assert.Contains("Line 8", b.Text("DetailPausedText"), StringComparison.Ordinal);
            b.Click("DetailPausedToggle");
            Assert.Contains("Line 1", b.Text("DetailPausedText"), StringComparison.Ordinal);
            b.Type("DetailPausedReply", "Take the second one");
            b.Click("DetailPausedSend");

            Assert.Equal([("b1", "Take the second one")], b.H.Talks.Sent);
            Assert.Equal([B], b.H.Talks.SentIn);
        });

    // ---------- answer-in-place.send-failed ----------

    [Fact]
    [Trait("AC", "answer-in-place.send-failed")]
    public void AFailedSend_SaysTheReason_AndKeepsTheChoices() => PagesBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1"));
            b.Ask(B, "b1", "q", Scope, Notice);
        },
        b =>
        {
            b.H.Sessions.RefusesAnswers = true;
            b.Open("WorkspaceOpen-tools-b1");
            b.Click("DetailQuestionOption-q-0-1");
            b.Click("DetailQuestionOther-q-1");
            b.Type("DetailQuestionOtherText-q-1", "都不要");

            b.Click("DetailQuestionSend-q");

            Assert.Contains("沒有收到", b.Text("DetailQuestionSendError-q"), StringComparison.Ordinal);
            Assert.Equal("DetailQuestionSend-q", ViewHost.Focused);
            Assert.True(b.IsPicked("DetailQuestionOption-q-0-1"));
            Assert.Equal("都不要", b.Typed("DetailQuestionOtherText-q-1"));
        });

    // ---------- answer-in-place.decision-only ----------

    [Fact]
    [Trait("AC", "answer-in-place.decision-only")]
    public void AnAnswer_LeavesTheLineCommentsOfTheSpec() => PagesBench.Run(
        b =>
        {
            b.H.Reviews.Files[B + @"\.claude\worktrees\b1"] = new ReviewFile(
                4,
                [.. Enumerable.Range(1, 3).Select(i => new ReviewComment("c" + i, "goal", "goal", "Comment " + i, CommentState.Draft, null, false, Now, null))],
                [],
                null);
            b.H.Put(B, new Shop("b1") { Questions = 2 });
            b.SessionOf(B, "b1");
        },
        b =>
        {
            b.Open("WorkspaceOpen-tools-b1");
            Assert.Contains("3", b.Text("DetailWaitCardHintText"), StringComparison.Ordinal);
            b.Click("DetailOpenCardOption-b1-q1-0");
            b.Click("DetailOpenCardOption-b1-q2-1");
            b.Click("DetailWaitCardSendButton");

            var (workspace, text) = Assert.Single(b.H.Talks.Sent);
            Assert.Equal("b1", workspace);
            Assert.Contains("q2", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Comment", text, StringComparison.Ordinal);
            Assert.Equal(3, b.H.Detail.Review.DraftCount);
        });

    // ---------- answer-in-place.draft-kept ----------

    [Theory]
    [Trait("AC", "answer-in-place.draft-kept")]
    [InlineData("other", "DetailQuestionOther-q-0", "DetailQuestionOtherText-q-0")]
    [InlineData("deny", "DetailPermissionDeny-p", "DetailPermissionDenyReason-p")]
    [InlineData("manual", "CheckFail-m1", "CheckSeen-m1")]
    public void WhatWasTyped_Stays_WhenThePageChanges_AndItsRowSaysSo(string kind, string open, string box) => PagesBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1", kind == "manual" ? "verify" : "implement") { ManualCases = kind == "manual" ? 1 : 0 });
            _ = kind switch
            {
                "other" => b.Ask(B, "b1", "q", Scope, Notice),
                "deny" => b.AskCommand(B, "b1", "p"),
                _ => b.SessionOf(B, "b1"),
            };
        },
        b =>
        {
            Assert.False(b.Shows("WorkspaceDraft-tools-b1"));
            b.Open("WorkspaceOpen-tools-b1");
            b.Click(open);
            b.Type(box, "先不要");

            b.Click("DetailBack");
            Assert.True(b.Shows("WorkspaceDraft-tools-b1"));

            b.Open("WorkspaceOpen-tools-b1");
            if (!b.Shows(box))
            {
                b.Click(open);
            }

            Assert.Equal("先不要", b.Typed(box));
        });

    // ---------- answer-in-place.which-rows ----------

    [Theory]
    [Trait("AC", "answer-in-place.which-rows")]
    [InlineData("question", DetailTab.Summary)]
    [InlineData("permission", DetailTab.Summary)]
    [InlineData("decisions", DetailTab.Summary)]
    [InlineData("manual", DetailTab.Checks)]
    [InlineData("undelivered", DetailTab.Checks)]
    [InlineData("failure", DetailTab.Summary)]
    [InlineData("paused", null)]
    [InlineData("spec-stop", DetailTab.Spec)]
    [InlineData("mockup-stop", DetailTab.Sketch)]
    [InlineData("terminal", DetailTab.Summary)]
    [InlineData("pr-open", null)]
    [InlineData("read-only", DetailTab.Spec)]
    [InlineData("close", DetailTab.Summary)]
    [InlineData("running", null)]
    [InlineData("idle", null)]
    public void APressOnARow_OpensItsPage(string reason, DetailTab? tab) => PagesBench.Run(b => Arrange(b, reason), b =>
    {
        b.Click("WorkspaceSurface-tools-w");

        PagesBench.Until(() => ReferenceEquals(b.H.Shell.CurrentViewModel, b.H.Detail), "The detail page");
        Assert.Equal(("w", B), (b.H.Detail.WorkspaceId, b.H.Window.RepositoryPath));
        if (tab is not null)
        {
            Assert.Equal(tab, b.H.Detail.SelectedTab);
        }
    });

    [Fact]
    [Trait("AC", "answer-in-place.which-rows")]
    public void EnterOnARow_OpensItsPage() => PagesBench.Run(b => Arrange(b, "question"), b =>
    {
        b.Enter("WorkspaceSurface-tools-w");

        PagesBench.Until(() => ReferenceEquals(b.H.Shell.CurrentViewModel, b.H.Detail), "The detail page");
        Assert.True(b.Shows("DetailQuestion-q"));
        Assert.Empty(b.H.Sessions.Answers);
    });

    // A new task has no page of its own yet.
    [Fact]
    [Trait("AC", "answer-in-place.which-rows")]
    public void APressOnANewTask_ShowsItsChat()
    {
        var session = Guid.Empty;
        PagesBench.Run(
            b =>
            {
                session = b.H.Chat(B, "Add an option", newTask: true);
                b.Prompt(InboxHub.Ask(session, "p", "dotnet test", PermissionRisk.Normal));
            },
            b =>
            {
                b.Click($"WorkspaceSurface-{session:D}");

                PagesBench.Until(() => b.H.Panel.ShownSessions.Contains(session), "The chat of the new task");
                Assert.Same(b.H.Workspaces, b.H.Shell.CurrentViewModel);
            });
    }

    // The workspace w of tools with one matter.
    private static void Arrange(PagesBench b, string reason)
    {
        b.H.Put(B, reason switch
        {
            "terminal" => new Shop("w", "spec") { Activity = AgentActivity.Waiting, At = Now },
            "running" => new Shop("w") { Activity = AgentActivity.Running, At = Now },
            "close" => new Shop("w", "pr") { Merged = true },
            "decisions" or "read-only" => new Shop("w") { Questions = 1 },
            "spec-stop" => new Shop("w", "spec") { Stop = ReviewStopKind.SpecFinal },
            "mockup-stop" => new Shop("w", "spec") { Stop = ReviewStopKind.Mockup },
            "manual" => new Shop("w", "verify") { ManualCases = 1 },
            "undelivered" => new Shop("w", "verify") { Undelivered = true },
            "pr-open" => new Shop("w", "pr"),
            _ => new Shop("w"),
        });
        switch (reason)
        {
            case "question": b.Ask(B, "w", "q", Scope); break;
            case "permission": b.AskCommand(B, "w", "p"); break;
            case "failure": b.H.Fail(b.SessionOf(B, "w")); break;
            case "paused": b.Stop(B, "w"); break;
            case "decisions" or "manual" or "undelivered": b.SessionOf(B, "w"); break;
            case "pr-open":
                var session = b.SessionOf(B, "w");
                b.Prompt(AskOf("pr", new AskedQuestion("PR", "https://github.com/o/r/pull/41 is open. Is it merged?", new("Merged, close it"), new("Change it"))) with { SessionId = session });
                b.Withdraw("pr");
                b.StopSession(session);
                break;
        }
    }
}
