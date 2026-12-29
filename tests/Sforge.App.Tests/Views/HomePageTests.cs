using System.Windows.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>The start page: one box that starts work, where the app opens and where 新工作 leads from every page.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class HomePageTests
{
    private const string Request = "Add a dark mode";

    private static void Nothing(AppBench b)
    {
    }

    private static string PendingRow(AppBench b, string key = "") => $"PendingRow-{key}{Assert.Single(b.Claudes).SessionId:D}";

    // ---------- home.landing ----------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("AC", "home.landing")]
    public void OpeningARepositoryOrAGroup_LandsOnTheStartPage(bool isGroup)
    {
        void Before(AppBench b)
        {
            b.Put(A, new BenchWork("w1"), new BenchWork("w2"), new BenchWork("w3"));
            b.AskIn(A, "w1", "q1");
            b.AskIn(A, "w2", "q2");
        }

        void Test(AppBench b)
        {
            b.WaitFor("HomePage");
            Assert.True(b.IsSelected("NewTaskButton"));
            Assert.Equal("NewTaskBox", Focused);

            string[] rail = [.. b.Ids("N").Where(id => id is "NewTaskButton" || (id.StartsWith("Nav", StringComparison.Ordinal) && id != "Navigation" && !id.EndsWith("Count", StringComparison.Ordinal)))];
            Assert.Equal(["NewTaskButton", "NavWorkspaces", "NavIssues", "NavChat", "NavNotes"], rail);
            Assert.Equal("2", b.Text("NavWorkspacesCount"));
        }

        if (isGroup)
        {
            InGroup(Before, Test);
        }
        else
        {
            Alone(Before, Test);
        }
    }

    // ---------- home.start ----------

    [Fact]
    [Trait("AC", "home.start")]
    public void AnEmptyBoxStartsNothing_AndEnterIsANewLine() => Alone(Nothing, b =>
    {
        b.WaitFor("HomePage");
        Assert.False(b.IsEnabled("NewTaskStart"));
        b.Type("NewTaskBox", "   ");
        Assert.False(b.IsEnabled("NewTaskStart"));

        b.Type("NewTaskBox", Request);
        Assert.True(b.IsEnabled("NewTaskStart"));
        b.Focus("NewTaskBox");
        ViewHost.Press(Key.Enter);
        Assert.Contains('\n', b.Typed("NewTaskBox"));
        Assert.Empty(b.Claudes);
        Assert.True(b.Shows("HomePage"));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("AC", "home.start")]
    public void ARequest_StartsTheTask_AndShowsItsChatBesideTheList(bool isKey) => Alone(b => b.Put(A, new BenchWork("w1")), b =>
    {
        b.WaitFor("HomePage");
        b.Type("NewTaskBox", Request);
        if (isKey)
        {
            b.Focus("NewTaskBox");
            b.Shortcut(Key.Enter, ModifierKeys.Control);
        }
        else
        {
            b.Click("NewTaskStart");
        }

        b.WaitForRightChat(Request);
        Assert.Equal([NewTaskPrompt.Compose(Request)], Assert.Single(b.Claudes).Sent);
        Assert.True(b.IsSelected("NavWorkspaces"));
        Assert.True(b.IsSelected(PendingRow(b)));
        Assert.True(b.Shows("WorkspaceRow-w1"));

        b.Click("NewTaskButton");
        Assert.Equal(string.Empty, b.Typed("NewTaskBox"));
    });

    [Fact]
    [Trait("AC", "home.start")]
    public void TheSelectedNewTask_BecomesItsWorkspace_WithTheSameChat() => Alone(b => b.Put(A, new BenchWork("w1")), b =>
    {
        b.WaitFor("HomePage");
        b.Type("NewTaskBox", Request);
        b.Click("NewTaskStart");
        b.WaitForRightChat(Request);
        var (row, pages) = (PendingRow(b), b.PagesLoaded);

        b.Link(A, b.Claudes[0].SessionId, "w9");

        b.WaitFor("WorkspaceRow-w9");
        Assert.False(b.Shows(row));
        Assert.True(b.IsSelected("WorkspaceRow-w9"));
        Assert.Contains(Request, b.RightChat.Text, StringComparison.Ordinal);
        Assert.Equal(pages, b.PagesLoaded);
    });

    // ---------- home.start-failed ----------

    [Fact]
    [Trait("AC", "home.start-failed")]
    public void AStartThatFails_KeepsThePageAndTheText_AndSaysWhy() => Alone(Nothing, b =>
    {
        b.StartError = new InvalidOperationException("claude is gone");
        b.WaitFor("HomePage");
        b.Type("NewTaskBox", Request);
        b.Click("NewTaskStart");

        Assert.Contains("claude is gone", TextOf(b.WaitFor("NewTaskError")), StringComparison.Ordinal);
        Assert.True(b.Shows("HomePage"));
        Assert.Equal(Request, b.Typed("NewTaskBox"));
        Assert.True(b.IsEnabled("NewTaskStart"));
    });

    [Fact]
    [Trait("AC", "home.start-failed")]
    public void WithoutClaudeCode_TheBoxAndTheButtonAreOff() => Alone(Nothing, b =>
    {
        b.WaitFor("HomePage");
        Assert.False(b.Shows("NewTaskUnavailableText"));

        b.LoseClaude();

        Assert.True(b.Shows("NewTaskUnavailableText"));
        Assert.False(b.IsEnabled("NewTaskBox"));
        Assert.False(b.IsEnabled("NewTaskStart"));
    });

    // ---------- home.other-repo ----------

    [Fact]
    [Trait("AC", "home.other-repo")]
    public void AStartInAnotherRepository_MakesItTheCurrentOne() => InGroup(Nothing, b =>
    {
        b.WaitFor("HomePage");
        Assert.Equal("app", b.Repository);
        b.Pick("NewTaskRepoComboBox", "tools");
        b.Type("NewTaskBox", Request);
        b.Click("NewTaskStart");

        b.WaitForRightChat(Request);
        Assert.Equal(B, Assert.Single(b.Claudes).Spec.WorkingDirectory);
        Assert.Equal("tools", b.Repository);
        Assert.True(b.IsSelected("NavWorkspaces"));
        Assert.True(b.IsSelected(PendingRow(b, "tools-")));
    });

    // ---------- home.shortcuts ----------

    [Theory]
    [InlineData("NavWorkspaces")]
    [InlineData("NavIssues")]
    [InlineData("NavChat")]
    [InlineData("NavNotes")]
    [Trait("AC", "home.shortcuts")]
    public void TheButtonAndCtrl0_LeadToTheBox_WithWhatWasTyped(string page) => Alone(Nothing, b =>
    {
        b.WaitFor("HomePage");
        b.Type("NewTaskBox", "half a thought");

        b.Click(page);
        Assert.False(b.Shows("HomePage"));
        b.Click("NewTaskButton");
        Assert.True(b.Shows("HomePage"));
        Assert.Equal("NewTaskBox", Focused);
        Assert.Equal("half a thought", b.Typed("NewTaskBox"));

        b.Click(page);
        Assert.False(b.Shows("HomePage"));
        b.Shortcut(Key.D0, ModifierKeys.Control);
        Assert.True(b.Shows("HomePage"));
        Assert.Equal("NewTaskBox", Focused);
        Assert.Equal("half a thought", b.Typed("NewTaskBox"));
    });

    [Fact]
    [Trait("AC", "home.shortcuts")]
    public void CtrlN_IsStillANewChat() => InGroup(Nothing, b =>
    {
        b.WaitFor("HomePage");
        b.Shortcut(Key.N, ModifierKeys.Control);
        Assert.True(b.IsSelected("NavChat"));
        Until(() => b.ChatsPage.Header is { Page.IsNew: true }, "The new chat");
    });

    [Fact]
    [Trait("AC", "home.shortcuts")]
    public void AltLeft_DoesNothing() => Alone(b => b.Put(A, new BenchWork("w1"), new BenchWork("w2")), b =>
    {
        b.Click("NavWorkspaces");
        b.Click("WorkspaceOpen-w1");
        b.WaitFor("DetailTitle");
        b.Focus("DetailTab-Summary");

        b.Shortcut(Key.Left, ModifierKeys.Alt);

        Assert.Equal(TitleOf(A, "w1"), b.Text("DetailTitle"));
        Assert.True(b.IsSelected("WorkspaceRow-w1"));
    });
}
