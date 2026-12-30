using System.Windows.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Cli;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>The workspaces page: a narrow list that always shows, and beside it the content or the chat of the selected row.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class WorkspacesPageTests
{
    private static void TwoAtWork(AppBench b)
    {
        b.Put(A, new BenchWork("w1"), new BenchWork("w2"));
        b.Agent(A, "w1");
        b.Agent(A, "w2");
    }

    private static void ShowsContent(AppBench b, string repository, string id, string key = "")
    {
        b.WaitFor("DetailTitle");
        Until(() => b.Text("DetailTitle") == TitleOf(repository, id), "The content of " + id);
        Assert.Contains(GoalOf(repository, id), b.AllText, StringComparison.Ordinal);
        Assert.False(b.Shows("ChatWebView"));
        Assert.True(b.IsSelected($"WorkspaceRow-{key}{id}"));
    }

    private static void ShowsChat(AppBench b, string repository, string id, string key = "")
    {
        b.WaitForRightChat(TalkOf(repository, id));
        Assert.False(b.Shows("DetailTabs"));
        Assert.True(b.IsSelected($"WorkspaceRow-{key}{id}"));
    }

    // ---------- workspaces.split ----------

    [Theory]
    [InlineData("WorkspaceTitle-w1")]
    [InlineData("WorkspaceOpen-w1")]
    [Trait("AC", "workspaces.split")]
    public void ARowOpensItsContentOnTheRight_AndTheListStays(string pressed) => Alone(TwoAtWork, b =>
    {
        b.Click("NavWorkspaces");
        Assert.True(b.Shows("WorkspacesNoneSelected"));
        b.Click(pressed);
        ShowsContent(b, A, "w1");
        Assert.True(b.Shows("WorkspaceRow-w2"));
        Assert.False(b.Shows("WorkspacesNoneSelected"));
        Assert.True(b.Place("DetailTitle").Left > b.Place("WorkspacesListPane").Right);
    });

    [Fact]
    [Trait("AC", "workspaces.split")]
    public void TheChatTakesTheWholeRight_AndTheSwitchGoesBetweenBoth() => Alone(TwoAtWork, b =>
    {
        b.Click("NavWorkspaces");
        b.Click("WorkspaceOpen-w1");
        ShowsContent(b, A, "w1");

        b.Click("WorkspaceChat-w2");
        ShowsChat(b, A, "w2");
        Assert.True(b.Shows("WorkspaceRow-w1"));

        b.Click("DetailShowContent");
        ShowsContent(b, A, "w2");

        b.Click("DetailShowChat");
        ShowsChat(b, A, "w2");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("AC", "workspaces.split")]
    public void AnotherPageAndBack_ChangesNothing(bool isChat) => Alone(
        b =>
        {
            string[] ids = [.. Enumerable.Range(1, 24).Select(i => $"w{i:00}")];
            b.Put(A, [.. ids.Select(id => new BenchWork(id))]);
            foreach (var id in ids)
            {
                b.Agent(A, id);
            }
        },
        b =>
        {
            b.Click("NavWorkspaces");
            b.Reveal("WorkspacesListBox", "WorkspaceRow-w20");
            b.Click(isChat ? "WorkspaceChat-w20" : "WorkspaceOpen-w20");
            b.WaitFor(isChat ? "ChatWebView" : "DetailTabs");
            var (offset, pages) = (b.ScrollerOf("WorkspacesListBox").VerticalOffset, b.PagesLoaded);
            Assert.True(offset > 0, "The list did not scroll.");

            b.Click("NavIssues");
            Assert.False(b.Shows("WorkspacesListPane"));
            b.Click("NavWorkspaces");

            Assert.True(b.IsSelected("WorkspaceRow-w20"));
            Assert.Equal(isChat, b.Shows("ChatWebView"));
            Assert.Equal(!isChat, b.Shows("DetailTabs"));
            Assert.Equal(offset, b.ScrollerOf("WorkspacesListBox").VerticalOffset);
            Assert.Equal(pages, b.PagesLoaded);
        });

    [Theory]
    [InlineData("WorkspaceOpen-w1")]
    [InlineData("WorkspaceChat-w1")]
    [Trait("AC", "workspaces.split")]
    public void WhenTheSelectedWorkspaceEnds_NothingIsSelected(string pressed) => Alone(TwoAtWork, b =>
    {
        b.Click("NavWorkspaces");
        b.Click(pressed);
        Assert.True(b.IsSelected("WorkspaceRow-w1"));

        b.Put(A, new BenchWork("w2"));

        b.WaitFor("WorkspacesNoneSelected");
        Assert.False(b.Shows("DetailTitle"));
        Assert.False(b.Shows("ChatWebView"));
        Assert.False(b.IsSelected("WorkspaceRow-w2"));
    });

    // ---------- workspaces.list-width ----------

    [Theory]
    [InlineData(1280, 300)]
    [InlineData(800, 248)]
    [Trait("AC", "workspaces.list-width")]
    public void TheListIsNarrow_AndTheRightTakesTheRest(double window, double list) => Alone(TwoAtWork, b =>
    {
        b.Resize(window);
        b.Click("NavWorkspaces");
        b.Click("WorkspaceOpen-w1");
        ShowsContent(b, A, "w1");
        Fits("DetailHeader");

        b.Click("DetailShowChat");
        ShowsChat(b, A, "w1");
        Fits("ChatWebView");

        // The margins of a page are at most 32.
        void Fits(string right)
        {
            Assert.Equal(list, b.Place("WorkspacesListPane").Width, 0.5);
            Assert.InRange(b.Place(right).Left - b.Place("WorkspacesListPane").Right, 0, 32);
            Assert.InRange(b.WindowWidth - b.Place(right).Right, 0, 32);
            Assert.False(b.ScrollsSideways);
        }
    });

    // ---------- workspaces.row ----------

    private static void OneOfEachState(AppBench b)
    {
        b.Put(A, new BenchWork("ask"), new BenchWork("stop"), new BenchWork("run"), new BenchWork("idle"), new BenchWork("done", "pr") { IsMerged = true });
        b.AskIn(A, "ask", "q1");
        b.EndTurn(b.Agent(A, "stop"), "I wait for the build.");
        b.Agent(A, "run");
    }

    [Fact]
    [Trait("AC", "workspaces.row")]
    public void ARowHasOnlyWhatTellsItApart_AndItsTwoButtons() => Alone(OneOfEachState, b =>
    {
        b.Click("NavWorkspaces");
        foreach (var id in (string[])["ask", "stop", "run", "idle", "done"])
        {
            var parts = b.IdsIn("WorkspaceRow-" + id);
            foreach (var part in (string[])["WorkspaceTitle-", "WorkspaceState-", "WorkspaceOpen-", "WorkspaceChat-"])
            {
                Assert.Contains(part + id, parts);
            }

            Assert.Empty(parts.Except([
                "WorkspaceTitle-" + id, "WorkspaceReason-" + id, "WorkspaceState-" + id, "WorkspaceTime-" + id, "WorkspaceOpen-" + id, "WorkspaceChat-" + id]));
        }

        Assert.True(b.Shows("WorkspaceReason-ask"));
        Assert.True(b.Shows("WorkspaceReason-stop"));
        Assert.False(b.Shows("WorkspaceReason-run"));
        Assert.False(b.Shows("WorkspaceReason-idle"));
    });

    [Fact]
    [Trait("AC", "workspaces.row")]
    public void ACountdownCanBeUndoneOnItsRow() => Alone(OneOfEachState, b =>
    {
        b.Click("NavWorkspaces");
        b.Click("WorkspaceOpen-ask");
        b.Pass(TimeSpan.FromSeconds(1));
        b.Click("DetailQuestionOption-q1-0-1");

        Assert.Equal(["WorkspaceUndo-ask"], b.Ids("WorkspaceUndo-"));
        b.In("WorkspaceRow-ask", "WorkspaceUndo-ask");
        b.Click("WorkspaceUndo-ask");
        b.Pass(TimeSpan.FromSeconds(10));
        Assert.Empty(b.Answered);
        Assert.False(b.Shows("WorkspaceUndo-ask"));
    });

    [Theory]
    [InlineData("ask", "implement|實作")]
    [InlineData("idle", "implement|實作")]
    [InlineData("done", "pr|PR/MR")]
    [Trait("AC", "workspaces.row")]
    public void TheTooltipHasTheRest(string id, string phase) => Alone(OneOfEachState, b =>
    {
        b.Click("NavWorkspaces");
        var tip = b.ToolTips("WorkspaceRow-" + id);
        Assert.Contains(TitleOf(A, id), tip, StringComparison.Ordinal);
        Assert.Matches($@"(?m)\b{id}\b", tip.Replace(TitleOf(A, id), string.Empty, StringComparison.Ordinal));
        Assert.Contains("feat", tip, StringComparison.Ordinal);
        Assert.Matches(phase, tip);
    });

    // ---------- workspaces.answer-right ----------

    [Fact]
    [Trait("AC", "workspaces.answer-right")]
    public void AQuestionIsAnsweredOnTheRight_AndItsRowDoesNotGrow() => Alone(OneOfEachState, b =>
    {
        b.Click("NavWorkspaces");
        var height = b.Place("WorkspaceRow-ask").Height;
        b.Click("WorkspaceTitle-ask");
        ShowsContent(b, A, "ask");
        Assert.Equal(height, b.Place("WorkspaceRow-ask").Height, 0.5);
        Assert.DoesNotContain(b.IdsIn("WorkspacesListPane"), id => id.StartsWith("Detail", StringComparison.Ordinal));

        b.In("DetailWaitCard", "DetailQuestionOption-q1-0-1");
        b.Pass(TimeSpan.FromSeconds(1));
        b.Click("DetailQuestionOption-q1-0-1");
        b.Pass(TimeSpan.FromSeconds(6));
        Assert.Equal(["q1"], b.Answered);
    });

    [Fact]
    [Trait("AC", "workspaces.answer-right")]
    public void AMergedWorkspaceIsClosedOnTheRight_AfterAQuestion() => Alone(OneOfEachState, b =>
    {
        b.Click("NavWorkspaces");
        b.Click("WorkspaceTitle-done");
        ShowsContent(b, A, "done");
        Assert.True(b.Shows("DetailClose"));
        b.Click("DetailClose");
        Assert.Empty(b.Closer.Closed);

        b.Click("DetailCloseConfirm");
        Until(() => b.Closer.Closed.Count == 1, "The close");
        Assert.Equal("done", b.Closer.Closed[0].WorkspaceId);
        b.WaitFor("WorkspacesNoneSelected");
    });

    // ---------- workspaces.keys ----------

    [Fact]
    [Trait("AC", "workspaces.keys")]
    public void ArrowsMoveOnlyTheFocus_EnterOpens_AndRightGoesToTheButtons() => Alone(b => b.Put(A, new BenchWork("w1"), new BenchWork("w2"), new BenchWork("w3")), b =>
    {
        b.Click("NavWorkspaces");
        var rows = b.Rows;
        Assert.Equal(3, rows.Length);
        var titles = rows.Select(r => TitleOf(A, r["WorkspaceRow-".Length..])).ToArray();
        b.Click(rows[0].Replace("Row", "Open", StringComparison.Ordinal));
        b.WaitFor("DetailTitle");
        b.FocusRow(rows[0]);

        ViewHost.Press(Key.Down);
        Assert.Equal(rows[1], b.FocusedRow);
        ViewHost.Press(Key.Down);
        Assert.Equal(rows[2], b.FocusedRow);
        ViewHost.Press(Key.Up);
        Assert.Equal(rows[1], b.FocusedRow);
        Assert.Equal(titles[0], b.Text("DetailTitle"));
        Assert.True(b.IsSelected(rows[0]));

        ViewHost.Press(Key.Enter);
        Until(() => b.Text("DetailTitle") == titles[1], "The content of the focused row");
        Assert.True(b.IsSelected(rows[1]));

        b.FocusRow(rows[1]);
        ViewHost.Press(Key.Right);
        Assert.Contains(Focused, (string[])[rows[1].Replace("Row", "Open", StringComparison.Ordinal), rows[1].Replace("Row", "Chat", StringComparison.Ordinal)]);
    });

    // ---------- workspaces.waiting-top ----------

    [Fact]
    [Trait("AC", "workspaces.waiting-top")]
    public void WhatWaitsInEveryRepository_StandsOnTop_AndNotAgainInItsRepository()
    {
        var chat = Guid.Empty;
        InGroup(
            b =>
            {
                b.Put(A, new BenchWork("a1"), new BenchWork("a2"));
                b.Put(B, new BenchWork("b1"), new BenchWork("b2"));
                b.AskIn(B, "b1", "q1");
                chat = b.Chat(A, "Look at the logs");
                b.Ask(chat, "q2");
                b.AskIn(A, "a1", "q3");
            },
            b =>
            {
                b.Click("NavWorkspaces");

                // What waits longest comes first.
                Assert.Equal(["WorkspaceRow-tools-b1", $"WorkspaceChatRow-app-{chat:D}", "WorkspaceRow-app-a1", "WorkspaceRow-app-a2", "WorkspaceRow-tools-b2"], b.Rows);
                Assert.True(b.Place("WorkspaceGroupTitle-waiting").Top < b.Place("WorkspaceRow-tools-b1").Top);
                Assert.True(b.Place("WorkspaceRepoTitle-app").Top > b.Place("WorkspaceRow-app-a1").Top);

                Assert.Contains("tools", TextWithout("WorkspaceRow-tools-b1", TitleOf(B, "b1")), StringComparison.Ordinal);
                Assert.Contains("app", TextWithout($"WorkspaceChatRow-app-{chat:D}", "Look at the logs"), StringComparison.Ordinal);
                Assert.Contains("app", TextWithout("WorkspaceRow-app-a1", TitleOf(A, "a1")), StringComparison.Ordinal);

                Assert.Contains("等你 2 在上面", b.Text("WorkspaceRepo-app"), StringComparison.Ordinal);
                Assert.Contains("等你 1 在上面", b.Text("WorkspaceRepo-tools"), StringComparison.Ordinal);

                b.Click("WorkspaceTitle-tools-b1");
                ShowsContent(b, B, "b1", "tools-");
                Assert.Equal("tools", b.Repository);

                string TextWithout(string row, string title) => b.Text(row).Replace(title, string.Empty, StringComparison.Ordinal);
            });
    }

    // ---------- workspaces.single-repo-chat ----------

    [Fact]
    [Trait("AC", "workspaces.single-repo-chat")]
    public void AChatThatWaits_StandsUnderWaiting_AlsoInASingleRepository()
    {
        var chat = Guid.Empty;
        Alone(
            b =>
            {
                b.Put(A, new BenchWork("w1"));
                chat = b.Chat(A, "Look at the logs");
                b.Ask(chat, "q1");
            },
            b =>
            {
                b.Click("NavWorkspaces");
                Assert.Equal([$"WorkspaceChatRow-{chat:D}", "WorkspaceRow-w1"], b.Rows);
                Assert.True(b.Shows("WorkspaceGroupTitle-waiting"));
                Assert.True(b.Shows($"WorkspaceChat-{chat:D}"));
                Assert.False(b.Shows($"WorkspaceOpen-{chat:D}"));
                Assert.Equal("1", b.Text("NavWorkspacesCount"));

                b.Click($"WorkspaceChatRow-{chat:D}");
                b.WaitForRightChat("Look at the logs");
                Assert.True(b.IsSelected($"WorkspaceChatRow-{chat:D}"));
                Assert.True(b.Shows("WorkspaceRow-w1"));
            });
    }

    // ---------- workspaces.next-waiting ----------

    private static void OneWaitsInEach(AppBench b)
    {
        b.Put(A, new BenchWork("a1"), new BenchWork("a2"));
        b.Put(B, new BenchWork("b1"));
        b.AskIn(A, "a1", "q1");
        b.AskIn(B, "b1", "q2");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("NavWorkspaces")]
    [InlineData("NavIssues")]
    [InlineData("NavChat")]
    [InlineData("NavNotes")]
    [Trait("AC", "workspaces.next-waiting")]
    public void F8_GoesThroughWhatWaits_FromEveryPage(string? page) => InGroup(OneWaitsInEach, b =>
    {
        if (page is not null)
        {
            b.Click(page);
        }

        foreach (var (repository, id, key) in ((string, string, string)[])[(A, "a1", "app"), (B, "b1", "tools"), (A, "a1", "app")])
        {
            b.Shortcut(Key.F8);
            ShowsContent(b, repository, id, key + "-");
            Assert.True(b.IsSelected("NavWorkspaces"));
            Assert.Equal(key, b.Repository);
            Until(() => Focused == "DetailWaitCardTitleText", "The focus on the title of what waits");
        }
    });

    [Fact]
    [Trait("AC", "workspaces.next-waiting")]
    public void TheButtonOfTheList_GoesToTheNextOne() => InGroup(OneWaitsInEach, b =>
    {
        b.Click("NavWorkspaces");
        b.Click("WorkspacesNextWaiting");
        ShowsContent(b, A, "a1", "app-");
        b.Click("WorkspacesNextWaiting");
        ShowsContent(b, B, "b1", "tools-");
        Until(() => Focused == "DetailWaitCardTitleText", "The focus on the title of what waits");
    });

    [Fact]
    [Trait("AC", "workspaces.next-waiting")]
    public void F8_ChangesNothing_WhenNothingWaits() => InGroup(b => b.Put(A, new BenchWork("a1")), b =>
    {
        b.WaitFor("HomePage");
        b.Shortcut(Key.F8);
        Assert.True(b.Shows("HomePage"));
        Assert.Equal("NewTaskBox", Focused);
    });

    // ---------- workspaces.repo-check ----------

    [Fact]
    [Trait("AC", "workspaces.repo-check")]
    public void ARepositoryWithSomethingToFix_ShowsItsWorkspaceAtOnce() => InGroup(
        b =>
        {
            b.Put(A, new BenchWork("a1"));
            b.Put(B, new BenchWork("b1"));
        },
        b =>
        {
            b.Click("NavWorkspaces");
            Assert.Equal("環境正常", b.NameOf("TopBarEnvironment"));
            b.Click("WorkspaceTitle-tools-b1");
            ShowsContent(b, B, "b1", "tools-");
            Assert.Equal("tools", b.Repository);
            Assert.False(b.Shows("CheckPage"));
            Assert.Contains("要修", b.NameOf("TopBarEnvironment"), StringComparison.Ordinal);
        },
        broken: B);

    // ---------- workspaces.finished ----------

    [Fact]
    [Trait("AC", "workspaces.finished")]
    public void AFinishedWorkspace_IsReadOnTheRight() => Alone(
        b =>
        {
            b.Put(A, new BenchWork("w1"));
            b.Archives.Tasks[A] =
            [
                new ArchivedTask("20261201-old", "Old one", "feat", "done", Now.AddDays(-9), Now.AddDays(-2), "https://x/pr/3", null, "feat/old"),
                new ArchivedTask("20261202-other", "Other one", "fix", "done", Now.AddDays(-9), Now.AddDays(-3), null, null, "fix/other"),
            ];
        },
        b =>
        {
            b.Click("NavWorkspaces");
            b.Click("WorkspacesFilter-Finished");
            b.WaitFor("FinishedRow-20261201-old");
            Assert.True(b.Shows("FinishedRow-20261202-other"));
            Assert.False(b.Shows("WorkspaceRow-w1"));
            Assert.True(b.Place("FinishedSearch").Top >= b.Place("WorkspacesFilter-Finished").Bottom);
            Assert.False(b.Shows("FinishedPr-20261201-old"));

            b.Click("FinishedOpen-20261201-old");
            b.WaitFor("DetailResultBanner");
            Assert.Equal("Old one", b.Text("DetailTitle"));
            Assert.True(b.IsSelected("FinishedRow-20261201-old"));
            Assert.True(b.Shows("FinishedRow-20261202-other"));
            Assert.False(b.Shows("ChatWebView"));
            Assert.False(b.Shows("DetailShowChat"));

            b.Click("DetailOpenPr");
            Assert.Equal(["https://x/pr/3"], b.Links.Opened);
        });

    // ---------- workspaces.pending ----------

    // A new task whose claude did not start, on the workspaces page; the next start works.
    private static Guid FailedStart(AppBench b)
    {
        b.StartError = new InvalidOperationException("claude is gone");
        b.WaitFor("HomePage");
        b.Type("NewTaskBox", "Add a dark mode");
        b.Click("NewTaskStart");
        b.WaitFor("NewTaskError");
        b.StartError = null;
        b.Click("NavWorkspaces");
        return Assert.Single(b.Claudes).SessionId;
    }

    [Fact]
    [Trait("AC", "workspaces.pending")]
    public void AFailedNewTask_ShowsItsChat_AndCanBeTriedAgain() => Alone(b => b.Put(A, new BenchWork("w1")), b =>
    {
        var session = FailedStart(b);
        b.Click($"PendingTitle-{session:D}");
        b.WaitForRightChat("Add a dark mode");
        Assert.True(b.IsSelected($"PendingRow-{session:D}"));
        Assert.True(b.Place($"PendingRemove-{session:D}").Left > b.Place("WorkspacesListPane").Right);

        var header = b.RightChat.Header!;
        Assert.True(header.Page?.CanRetry, "The chat offers no retry.");
        b.FromRightChat(new RetryMessage(header.Conversation!));
        Until(() => b.Claudes.Count == 2, "The second start");
    });

    [Fact]
    [Trait("AC", "workspaces.pending")]
    public void ARemovedNewTask_LeavesTheList_AndKeepsItsChat() => Alone(b => b.Put(A, new BenchWork("w1")), b =>
    {
        var session = FailedStart(b);
        b.Click($"PendingTitle-{session:D}");
        b.WaitForRightChat("Add a dark mode");
        b.Click($"PendingRemove-{session:D}");

        b.WaitFor("WorkspacesNoneSelected");
        Assert.Equal(["WorkspaceRow-w1"], b.Rows);
        b.Click("NavChat");
        Assert.True(b.Shows($"ChatRow-{session:D}"));
    });
}
