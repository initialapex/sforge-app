using System.Windows.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>A row that waits expands in its place, with the card and the draft of the detail page (expand-in-place decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class AnswerInPlaceTests
{
    private const string Row1 = "OverviewWorkspace-tools-b1";
    private const string Row2 = "OverviewWorkspace-tools-b2";
    private const string Card1 = "OverviewCard-tools-b1";
    private const string Card2 = "OverviewCard-tools-b2";
    private const string More = "DetailWaitCardMoreText";
    private const string Title = "DetailWaitCardTitleText";

    // Two workspaces of tools with a permission each: b1 waits longer.
    private static void TwoCommands(InPlaceBench b)
    {
        b.H.Put(B, new Shop("b1"), new Shop("b2"));
        b.AskCommand(B, "b1", "p1");
        b.AskCommand(B, "b2", "p2");
    }

    private static void StaysOnOverview(InPlaceBench b)
    {
        Assert.Same(b.H.Overview, b.H.Shell.CurrentViewModel);
        Assert.Equal(A, b.H.Window.RepositoryPath);
    }

    private static void OpenDetail(InPlaceBench b, string openButton)
    {
        b.Click(openButton);
        InPlaceBench.Until(() => ReferenceEquals(b.H.Shell.CurrentViewModel, b.H.Detail), "The detail page");
    }

    // Presses Esc until the card is gone; each press takes one step back.
    private static void EscapeFrom(InPlaceBench b, string card)
    {
        for (var i = 0; i < 4 && b.Shows(card); i++)
        {
            ViewHost.Press(Key.Escape);
        }

        Assert.False(b.Shows(card), "Esc did not collapse the row.");
    }

    // ---------- answer-in-place.expand-one ----------

    [Fact]
    [Trait("AC", "answer-in-place.expand-one")]
    public void Enter_ExpandsTheRowInItsPlace_AndOnlyOneIsExpanded() => InPlaceBench.Run(TwoCommands, b =>
    {
        b.Enter(Row1);
        b.In(Card1, "DetailPermission-p1");
        Assert.Equal(Row1, ViewHost.Focused);
        StaysOnOverview(b);

        b.Enter(Row2);
        b.In(Card2, "DetailPermission-p2");
        Assert.False(b.Shows(Card1));
        Assert.Equal(Row2, ViewHost.Focused);

        ViewHost.Press(Key.Enter);
        Assert.False(b.Shows(Card2));
        Assert.Equal(Row2, ViewHost.Focused);

        b.Click(Row2);
        Assert.True(b.Shows(Card2));
        ViewHost.Press(Key.Escape);
        Assert.False(b.Shows(Card2));
        Assert.Equal(Row2, ViewHost.Focused);
    });

    [Fact]
    [Trait("AC", "answer-in-place.expand-one")]
    public void TheWorkspaceList_ExpandsTheSameWay() => InPlaceBench.Run(TwoCommands, b =>
    {
        const string First = "WorkspaceToggle-tools-b1";
        const string Second = "WorkspaceToggle-tools-b2";
        b.ShowList();

        b.Enter(First);
        b.In("WorkspaceCard-tools-b1", "DetailPermission-p1");
        Assert.Equal(First, ViewHost.Focused);
        Assert.Same(b.H.Workspaces, b.H.Shell.CurrentViewModel);
        Assert.Equal(A, b.H.Window.RepositoryPath);

        b.Enter(Second);
        b.In("WorkspaceCard-tools-b2", "DetailPermission-p2");
        Assert.False(b.Shows("WorkspaceCard-tools-b1"));

        ViewHost.Press(Key.Escape);
        Assert.False(b.Shows("WorkspaceCard-tools-b2"));
        Assert.Equal(Second, ViewHost.Focused);
    });

    // ---------- answer-in-place.which-rows ----------

    [Theory]
    [Trait("AC", "answer-in-place.which-rows")]
    [InlineData("question", "DetailQuestion-q")]
    [InlineData("permission", "DetailPermission-p")]
    [InlineData("decisions", "DetailOpenCards")]
    [InlineData("manual", "Check-m1")]
    [InlineData("undelivered", "ChecksHandoff")]
    [InlineData("failure", "DetailFailure")]
    [InlineData("paused", "DetailPausedReply")]
    public void WhatCanBeHandledHere_ExpandsInPlace(string reason, string content) => InPlaceBench.Run(b => Arrange(b, reason), b =>
    {
        const string Row = "OverviewWorkspace-tools-w";

        b.Click(Row);

        b.In("OverviewCard-tools-w", content);
        StaysOnOverview(b);
        Assert.True(b.Shows("OverviewOpen-tools-w"));
    });

    [Theory]
    [Trait("AC", "answer-in-place.which-rows")]
    [InlineData("spec-stop", DetailTab.Spec)]
    [InlineData("mockup-stop", DetailTab.Sketch)]
    [InlineData("terminal", DetailTab.Summary)]
    [InlineData("pr-open", null)]
    [InlineData("read-only", DetailTab.Spec)]
    [InlineData("close", DetailTab.Summary)]
    [InlineData("running", null)]
    [InlineData("idle", null)]
    public void TheOtherRows_OpenTheirPageAsBefore(string reason, DetailTab? tab) => InPlaceBench.Run(b => Arrange(b, reason), b =>
    {
        Assert.True(b.Shows("OverviewOpen-tools-w"));

        b.Click("OverviewWorkspace-tools-w");

        InPlaceBench.Until(() => ReferenceEquals(b.H.Shell.CurrentViewModel, b.H.Detail), "The detail page");
        Assert.Equal(("w", B), (b.H.Detail.WorkspaceId, b.H.Window.RepositoryPath));
        if (tab is not null)
        {
            Assert.Equal(tab, b.H.Detail.SelectedTab);
        }
    });

    // A chat whose agent stopped is no row of the list; a new task is.
    [Theory]
    [Trait("AC", "answer-in-place.which-rows")]
    [InlineData("Chat", "question", "DetailQuestion-q")]
    [InlineData("Chat", "permission", "DetailPermission-p")]
    [InlineData("Chat", "failure", "DetailFailure")]
    [InlineData("Pending", "question", "DetailQuestion-q")]
    [InlineData("Pending", "permission", "DetailPermission-p")]
    [InlineData("Pending", "failure", "DetailFailure")]
    [InlineData("Pending", "paused", "DetailPausedReply")]
    public void AChatAndANewTask_ExpandInPlace_AndOpenTheirChat(string kind, string reason, string content)
    {
        var session = Guid.Empty;
        InPlaceBench.Run(
            b =>
            {
                session = b.H.Chat(B, "Add an option", newTask: kind == "Pending");
                switch (reason)
                {
                    case "question": b.Prompt(AskOf("q", Scope) with { SessionId = session }); break;
                    case "permission": b.Prompt(InboxHub.Ask(session, "p", "dotnet test", PermissionRisk.Normal)); break;
                    case "failure": b.H.Fail(session); break;
                    default: b.StopSession(session); break;
                }
            },
            b =>
            {
                b.Click($"Overview{kind}-tools-{session:D}");

                b.In($"Overview{kind}Card-tools-{session:D}", content);
                StaysOnOverview(b);

                b.Click($"Overview{kind}Open-tools-{session:D}");
                InPlaceBench.Until(() => ReferenceEquals(b.H.Shell.CurrentViewModel, b.H.Chats), "The chats page");
                Assert.Equal(session, b.H.Chats.Selected?.SessionId);
            });
    }

    // The workspace w of tools with one matter.
    private static void Arrange(InPlaceBench b, string reason)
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

    // ---------- answer-in-place.same-card ----------

    [Fact]
    [Trait("AC", "answer-in-place.same-card")]
    public void AQuestion_HasTheSameCardAndDraft_InTheRowAndOnTheDetailPage() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1"));
            b.Ask(B, "b1", "q", Scope, Notice);
        },
        b =>
        {
            b.Click(Row1);
            var inRow = b.In(Card1, "DetailWaitCard");
            var kind = b["DetailQuestion-q"].DataContext.GetType();
            b.Click("DetailQuestionOption-q-0-1");
            b.Click("DetailQuestionOther-q-1");
            b.Type("DetailQuestionOtherText-q-1", "都不要");

            OpenDetail(b, "OverviewOpen-tools-b1");
            Assert.Equal(inRow.DataContext.GetType(), b["DetailWaitCard"].DataContext.GetType());
            Assert.Equal(kind, b["DetailQuestion-q"].DataContext.GetType());
            Assert.True(b.IsPicked("DetailQuestionOption-q-0-1"));
            Assert.Equal("都不要", b.Typed("DetailQuestionOtherText-q-1"));

            b.Click("DetailQuestionOption-q-0-0");
            b.Type("DetailQuestionOtherText-q-1", "只要聲音");
            b.ShowOverview();
            b.Click(Row1);
            Assert.True(b.IsPicked("DetailQuestionOption-q-0-0"));
            Assert.Equal("只要聲音", b.Typed("DetailQuestionOtherText-q-1"));
        });

    [Fact]
    [Trait("AC", "answer-in-place.same-card")]
    public void AnOpenEntryAndAManualCheck_KeepTheirDraft_BetweenTheRowAndTheDetailPage() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1") { Questions = 1 }, new Shop("b2", "verify") { ManualCases = 1 });
            b.SessionOf(B, "b1");
            b.SessionOf(B, "b2");
        },
        b =>
        {
            b.Click(Row1);
            b.In(Card1, "DetailOpenCards");
            b.Click("DetailOpenCardOption-b1-q1-1");
            b.Click(Row2);
            b.In(Card2, "Check-m1");
            b.Click("CheckFail-m1");
            b.Type("CheckSeen-m1", "沒有打勾");

            OpenDetail(b, "OverviewOpen-tools-b2");
            Assert.Equal("沒有打勾", b.Typed("CheckSeen-m1"));
            b.Type("CheckSeen-m1", "畫面空白");
            b.ShowOverview();
            b.Click(Row2);
            Assert.Equal("畫面空白", b.Typed("CheckSeen-m1"));

            OpenDetail(b, "OverviewOpen-tools-b1");
            b.H.Detail.SelectedTab = DetailTab.Summary;
            ViewHost.Drain();
            Assert.True(b.IsPicked("DetailOpenCardOption-b1-q1-1"));
        });

    // ---------- answer-in-place.several ----------

    [Fact]
    [Trait("AC", "answer-in-place.several")]
    public void SeveralMatters_ComeOneAfterTheOther_InTheSamePlace() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1", "verify") { Questions = 1, ManualCases = 1 }, new Shop("b2"));
            b.AskCommand(B, "b1", "p1");
            b.AskCommand(B, "b2", "p2");
        },
        b =>
        {
            b.Click(Row1);
            b.In(Card1, "DetailPermission-p1");
            Assert.False(b.Shows("DetailOpenCards"));
            Assert.False(b.Shows("Check-m1"));
            Assert.Equal("另有 2 件", b.Text(More));
            var top = b.Top(Card1);

            b.Click("DetailPermissionAllow-p1");
            b.In(Card1, "DetailOpenCards");
            Assert.Equal(top, b.Top(Card1), 1.0);
            Assert.Equal(Title, ViewHost.Focused);
            b.Pass(1);
            ViewHost.Press(Key.Enter);
            Assert.Equal(["p1"], b.H.Sessions.Answers.Select(a => a.RequestId));
            Assert.Empty(b.H.Talks.Sent);

            b.Click("DetailOpenCardOption-b1-q1-0");
            b.Click("DetailWaitCardSendButton");
            Assert.Single(b.H.Talks.Sent);
            b.In(Card1, "Check-m1");

            b.Pass(1);
            b.Click("CheckPass-m1");
            b.Pass(5);
            Assert.Single(b.H.Recorder.Calls);
            b.H.Put(B, new Shop("b1", "verify"), new Shop("b2"));
            ViewHost.Drain();
            Assert.Equal(Row2, ViewHost.Focused);
            Assert.False(b.Shows(Card2));
        });

    // ---------- answer-in-place.right-target ----------

    // The workspace "same" in the current repository app and in tools, with the same matter.
    private static void Both(InPlaceBench b, Shop shop)
    {
        b.H.Put(A, shop with { Id = "same" });
        b.H.Put(B, shop with { Id = "same" });
    }

    [Fact]
    [Trait("AC", "answer-in-place.right-target")]
    public void AnAnswer_ReachesTheSessionOfTheRowsRepository() => InPlaceBench.Run(
        b =>
        {
            Both(b, new Shop("same"));
            b.Ask(A, "same", "a", Scope, Notice);
            b.Ask(B, "same", "b", Scope, Notice);
        },
        b =>
        {
            b.Click("OverviewWorkspace-tools-same");
            b.Click("DetailQuestionOption-b-0-1");
            Assert.False(b.Hub.State.In(A)!.QuestionDrafts.ContainsKey("a"));
            b.Click("DetailQuestionOption-b-1-0");
            b.Click("DetailQuestionSend-b");

            Assert.Equal(["b"], b.H.Sessions.Answers.Select(a => a.RequestId));
            Assert.Equal(A, b.H.Window.RepositoryPath);
            Assert.True(b.H.Overview.Workspaces.Single(r => r.AutomationId == "OverviewWorkspace-app-same").IsWaiting);
        });

    [Fact]
    [Trait("AC", "answer-in-place.right-target")]
    public void OpenEntriesAndManualChecks_GoToTheRowsRepository() => InPlaceBench.Run(
        b =>
        {
            Both(b, new Shop("same", "verify") { Questions = 1, ManualCases = 1 });
            b.SessionOf(A, "same");
            b.SessionOf(B, "same");
        },
        b =>
        {
            b.Click("OverviewWorkspace-tools-same");
            b.Click("DetailOpenCardOption-same-q1-1");
            b.Click("DetailWaitCardSendButton");
            Assert.Equal([B], b.H.Talks.SentIn);
            Assert.False(b.Hub.State.In(A)!.Drafts.ContainsKey("same"));

            b.Pass(1);
            b.Click("CheckPass-m1");
            b.Pass(5);
            var call = Assert.Single(b.H.Recorder.Calls);
            Assert.Equal((B, B + @"\.claude\worktrees\same"), (call.Repository, call.Worktree));
            Assert.Equal(A, b.H.Window.RepositoryPath);
        });

    [Fact]
    [Trait("AC", "answer-in-place.right-target")]
    public void ARestart_IsOfTheRowsAgent()
    {
        var failed = Guid.Empty;
        InPlaceBench.Run(
            b =>
            {
                Both(b, new Shop("same"));
                b.H.Fail(b.SessionOf(A, "same"));
                b.H.Fail(failed = b.SessionOf(B, "same"));
            },
            b =>
            {
                b.Click("OverviewWorkspace-tools-same");
                b.In("OverviewCard-tools-same", "DetailFailure");
                b.Click("OverviewRestart-tools-same");

                Assert.Equal([failed], b.H.Sessions.Restarts);
                Assert.Equal(A, b.H.Window.RepositoryPath);
            });
    }

    [Fact]
    [Trait("AC", "answer-in-place.right-target")]
    public void ARequestOfAnotherWorkspace_IsNotAnswered_AndTheRowSaysSo() => InPlaceBench.Run(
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
            Assert.True(b.H.Overview.Workspaces.Single(r => r.AutomationId == "OverviewWorkspace-tools-same").HasSendError);
            Assert.False(b.H.Overview.Workspaces.Single(r => r.AutomationId == "OverviewWorkspace-app-same").HasSendError);

            Assert.Null(b.H.Waits.Answer(new WaitAddress(B, "same"), "b", PermissionAnswer.AllowOnce));
            Assert.Equal(["b"], b.H.Sessions.Answers.Select(a => a.RequestId));
        });

    // ---------- answer-in-place.no-blind-allow ----------

    private static void NormalAndRisky(InPlaceBench b)
    {
        b.H.Put(B, new Shop("b1"), new Shop("b2"));
        b.AskCommand(B, "b1", "p1");
        b.AskCommand(B, "b2", "p2", PermissionRisk.Risky, "git push --force origin feat/x", new GuardFinding("git-push-force", "Force push rewrites history."));
    }

    [Fact]
    [Trait("AC", "answer-in-place.no-blind-allow")]
    public void ACollapsedRow_HasNoAllow_AndTwoEntersAllowNothing() => InPlaceBench.Run(NormalAndRisky, b =>
    {
        foreach (var row in (string[])[Row1, Row2])
        {
            b.Focus(row);
            List<string?> buttons = [];
            for (var i = 0; i < 6; i++)
            {
                ViewHost.Press(Key.Right);
                buttons.Add(ViewHost.Focused);
            }

            Assert.Contains(InPlaceBench.Part(row, "Open"), buttons);
            Assert.DoesNotContain(buttons, id => id!.Contains("Allow", StringComparison.Ordinal));
            Assert.DoesNotContain("允許一次", b.Text("OverviewWorkspacesList"), StringComparison.Ordinal);

            b.Enter(row);
            ViewHost.Press(Key.Enter);
            Assert.Empty(b.H.Sessions.Answers);
        }
    });

    [Fact]
    [Trait("AC", "answer-in-place.no-blind-allow")]
    public void ARiskyCommand_ShowsAllOfIt_AndDenyIsTheMainButton() => InPlaceBench.Run(NormalAndRisky, b =>
    {
        b.Click(Row2);

        b.In(Card2, "DetailPermission-p2");
        Assert.Contains("git push --force origin feat/x", b.Text("DetailPermissionCommand-p2"), StringComparison.Ordinal);
        Assert.Contains("Force push rewrites history.", b.Text("DetailPermissionReason-p2"), StringComparison.Ordinal);
        var prompt = Assert.IsType<PermissionItemViewModel>(b["DetailPermission-p2"].DataContext);
        Assert.Equal((false, true), (prompt.IsAllowDefault, prompt.IsDenyDefault));
    });

    // ---------- answer-in-place.after-send ----------

    private static void ThreeCommands(InPlaceBench b)
    {
        b.H.Put(B, new Shop("b1"), new Shop("b2"), new Shop("b3"));
        b.AskCommand(B, "b1", "p1");
        b.AskCommand(B, "b2", "p2");
        b.AskCommand(B, "b3", "p3");
    }

    [Fact]
    [Trait("AC", "answer-in-place.after-send")]
    public void AfterASend_TheFocusGoesToTheNextRow_WhichStaysCollapsed() => InPlaceBench.Run(ThreeCommands, b =>
    {
        var rows = b.Rows;
        b.Click(Row1);
        b.Click("DetailPermissionAllow-p1");

        Assert.Equal(["p1"], b.H.Sessions.Answers.Select(a => a.RequestId));
        Assert.Equal(rows, b.Rows);
        Assert.Contains("已送出", b.Text("OverviewWorkspaceReason-tools-b1"), StringComparison.Ordinal);
        Assert.Equal(Row2, ViewHost.Focused);
        Assert.False(b.Shows(Card1));
        Assert.False(b.Shows(Card2));
        StaysOnOverview(b);
    });

    [Fact]
    [Trait("AC", "answer-in-place.after-send")]
    public void AfterTheLastRow_TheFocusGoesToTheTop_AndStaysWithNothingLeft() => InPlaceBench.Run(ThreeCommands, b =>
    {
        b.Click("OverviewWorkspace-tools-b3");
        b.Click("DetailPermissionAllow-p3");
        Assert.Equal(Row1, ViewHost.Focused);

        b.Click(Row1);
        b.Click("DetailPermissionAllow-p1");
        Assert.Equal(Row2, ViewHost.Focused);

        b.Click(Row2);
        b.Click("DetailPermissionAllow-p2");
        Assert.Equal(Row2, ViewHost.Focused);
        Assert.False(b.Shows(Card2));
    });

    [Fact]
    [Trait("AC", "answer-in-place.after-send")]
    public void InTheWorkspaceList_ACollapsedSection_KeepsItsRowsAndTakesTheFocus() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(A, new Shop("a1"));
            b.H.Put(B, new Shop("b1"));
            b.AskCommand(A, "a1", "a");
            b.AskCommand(B, "b1", "b");
        },
        b =>
        {
            b.ShowList();
            b.H.Workspaces.ToggleRepositoryCommand.Execute(b.H.Workspaces.Repositories.Single(r => r.Key == "tools"));
            ViewHost.Drain();

            b.Click("WorkspaceToggle-app-a1");
            b.Click("DetailPermissionAllow-a");

            Assert.Equal("WorkspaceRepoToggle-tools", ViewHost.Focused);
            Assert.True(b.H.Workspaces.Repositories.Single(r => r.Key == "tools").IsCollapsed);
        });

    // ---------- answer-in-place.undo ----------

    private static void QuestionAndCommand(InPlaceBench b)
    {
        b.H.Put(B, new Shop("b1"), new Shop("b2"));
        b.Ask(B, "b1", "q", Scope);
        b.AskCommand(B, "b2", "p2");
    }

    [Fact]
    [Trait("AC", "answer-in-place.undo")]
    public void APick_MovesTheFocusAtOnce_AndCanBeUndoneOnItsRow() => InPlaceBench.Run(QuestionAndCommand, b =>
    {
        b.Click(Row1);
        b.Click("DetailQuestionOption-q-0-1");
        Assert.Equal(Row2, ViewHost.Focused);
        Assert.True(b.Shows("OverviewUndo-tools-b1"));
        Assert.Empty(b.H.Sessions.Answers);

        b.Pass(4);
        b.Click("OverviewUndo-tools-b1");
        b.Pass(10);
        Assert.Empty(b.H.Sessions.Answers);
        Assert.True(b.H.Overview.Workspaces.Single(r => r.AutomationId == Row1).IsWaiting);
        Assert.False(b.Shows("OverviewUndo-tools-b1"));
    });

    [Fact]
    [Trait("AC", "answer-in-place.undo")]
    public void APickThatIsNotUndone_IsSentOnce() => InPlaceBench.Run(QuestionAndCommand, b =>
    {
        b.Click(Row1);
        b.Click("DetailQuestionOption-q-0-1");
        Assert.Equal(Row2, ViewHost.Focused);

        b.Pass(5);
        b.Pass(10);
        Assert.Equal(["q"], b.H.Sessions.Answers.Select(a => a.RequestId));
        Assert.Equal(Row2, ViewHost.Focused);
    });

    [Fact]
    [Trait("AC", "answer-in-place.undo")]
    public void APass_KeepsTheRowOpen_UntilItIsWritten() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1", "verify") { ManualCases = 1 }, new Shop("b2", "verify") { ManualCases = 1 });
            b.SessionOf(B, "b1");
            b.SessionOf(B, "b2");
        },
        b =>
        {
            b.Click(Row1);
            b.Click("CheckPass-m1");
            b.Pass(4);
            b.In(Card1, "CheckUndo-m1");
            Assert.Empty(b.H.Recorder.Calls);
            Assert.NotEqual(Row2, ViewHost.Focused);

            b.Pass(1);
            Assert.Single(b.H.Recorder.Calls);
            b.H.Put(B, new Shop("b1", "verify"), new Shop("b2", "verify") { ManualCases = 1 });
            ViewHost.Drain();
            Assert.Equal(Row2, ViewHost.Focused);
            Assert.False(b.Shows(Card2));
        });

    // ---------- answer-in-place.paused ----------

    [Fact]
    [Trait("AC", "answer-in-place.paused")]
    public void AnAgentThatStopped_TakesAReplyInItsRow_AndCountsAsNothingThatWaits() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(A, new Shop("a1"));
            b.H.Put(B, new Shop("b1"));
            b.AskCommand(A, "a1", "p");
            b.Stop(B, "b1", string.Join('\n', Enumerable.Range(1, 8).Select(i => "Line " + i)));
        },
        b =>
        {
            Assert.Equal(1, b.H.Overview.WaitingCount);
            b.Focus("OverviewWorkspace-app-a1");
            b.Next();
            Assert.Equal("OverviewWorkspace-app-a1", ViewHost.Focused);

            b.Click(Row1);
            Assert.Contains("Line 1", b.In(Card1, "DetailPausedText") is { } text ? OneCardBench.TextOf(text) : string.Empty, StringComparison.Ordinal);
            b.Type("DetailPausedReply", "Take the second one");
            b.Click("DetailPausedSend");

            Assert.Equal([("b1", "Take the second one")], b.H.Talks.Sent);
            Assert.Equal([B], b.H.Talks.SentIn);
            Assert.Equal(A, b.H.Window.RepositoryPath);
        });

    // ---------- answer-in-place.send-failed ----------

    [Fact]
    [Trait("AC", "answer-in-place.send-failed")]
    public void AFailedSend_LeavesTheRowOpen_WithTheReasonAndTheChoices() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1"), new Shop("b2"));
            b.Ask(B, "b1", "q", Scope, Notice);
            b.AskCommand(B, "b2", "p2");
        },
        b =>
        {
            b.H.Sessions.RefusesAnswers = true;
            b.Click(Row1);
            b.Click("DetailQuestionOption-q-0-1");
            b.Click("DetailQuestionOther-q-1");
            b.Type("DetailQuestionOtherText-q-1", "都不要");

            b.Click("DetailQuestionSend-q");

            b.In(Card1, "DetailQuestionSendError-q");
            Assert.Contains("沒有收到", b.Text("DetailQuestionSendError-q"), StringComparison.Ordinal);
            Assert.Equal("DetailQuestionSend-q", ViewHost.Focused);
            Assert.True(b.IsPicked("DetailQuestionOption-q-0-1"));
            Assert.Equal("都不要", b.Typed("DetailQuestionOtherText-q-1"));
        });

    [Fact]
    [Trait("AC", "answer-in-place.send-failed")]
    public void AFailureAfterTheFocusLeft_IsToldOnItsRow_AndMovesNoFocus() => InPlaceBench.Run(QuestionAndCommand, b =>
    {
        b.H.Sessions.RefusesAnswers = true;
        b.Click(Row1);
        b.Click("DetailQuestionOption-q-0-1");
        Assert.Equal(Row2, ViewHost.Focused);

        b.Pass(5);

        Assert.Equal(Row2, ViewHost.Focused);
        Assert.Contains("沒送出", b.Text("OverviewWorkspaceReason-tools-b1"), StringComparison.Ordinal);
        Assert.True(b.H.Overview.Workspaces.Single(r => r.AutomationId == Row1).IsWaiting);
    });

    // ---------- answer-in-place.decision-only ----------

    [Fact]
    [Trait("AC", "answer-in-place.decision-only")]
    public void AnAnswerInTheRow_LeavesTheLineCommentsOfTheSpec() => InPlaceBench.Run(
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
            b.Click(Row1);
            Assert.Contains("3", b.Text("DetailWaitCardHintText"), StringComparison.Ordinal);
            b.Click("DetailOpenCardOption-b1-q1-0");
            b.Click("DetailOpenCardOption-b1-q2-1");
            b.Click("DetailWaitCardSendButton");

            var (workspace, text) = Assert.Single(b.H.Talks.Sent);
            Assert.Equal("b1", workspace);
            Assert.Contains("q2", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Comment", text, StringComparison.Ordinal);

            OpenDetail(b, "OverviewOpen-tools-b1");
            Assert.Equal(3, b.H.Detail.Review.DraftCount);
        });

    // ---------- answer-in-place.draft-kept ----------

    [Theory]
    [Trait("AC", "answer-in-place.draft-kept")]
    [InlineData("other", "DetailQuestionOther-q-0", "DetailQuestionOtherText-q-0")]
    [InlineData("deny", "DetailPermissionDeny-p", "DetailPermissionDenyReason-p")]
    [InlineData("manual", "CheckFail-m1", "CheckSeen-m1")]
    public void WhatWasTyped_Stays_WhenTheRowCollapsesAndThePageChanges(string kind, string open, string box) => InPlaceBench.Run(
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
            b.Click(Row1);
            b.Click(open);
            b.Type(box, "先不要");
            b.Focus(box);

            EscapeFrom(b, Card1);
            Assert.Equal(Row1, ViewHost.Focused);
            Assert.True(b.Shows("OverviewDraft-tools-b1"));
            HasText();

            b.ShowList();
            b.ShowOverview();
            HasText();

            void HasText()
            {
                b.Click(Row1);
                if (!b.Shows(box))
                {
                    b.Click(open);
                }

                Assert.Equal("先不要", b.Typed(box));
            }
        });
}
