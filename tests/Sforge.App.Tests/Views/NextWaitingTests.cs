using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>下一件等你 on the detail page, and F8 on every page: nothing moves until it is pressed (next-waiting decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class NextWaitingTests
{
    private const string NextButton = "DetailNextWaiting";
    private const string Note = "DetailNextRepoNote";
    private const string None = "DetailNextNoneText";

    // ---------- next-waiting.detail ----------

    [Theory]
    [Trait("AC", "next-waiting.detail")]
    [InlineData(true)]
    [InlineData(false)]
    public void TheNextOneOfTheSameRepository_IsNamed_AndOpens(bool byKey) => PagesBench.Run(
        b =>
        {
            b.H.Put(A, new Shop("same"), new Shop("a2"));
            b.AskCommand(A, "same", "p1");
            b.AskCommand(A, "a2", "p2");
        },
        b =>
        {
            b.Open("WorkspaceOpen-app-same");
            Assert.Contains("Title a2", b.Text(NextButton), StringComparison.Ordinal);
            Assert.False(b.Shows(Note));

            Press(b, byKey);

            PagesBench.Until(() => b.H.Detail.WorkspaceId == "a2", "The next workspace");
            Assert.True(b.Shows("DetailPermission-p2"));
            Assert.Equal(A, b.H.Window.RepositoryPath);
        });

    [Theory]
    [Trait("AC", "next-waiting.detail")]
    [InlineData(true)]
    [InlineData(false)]
    public void TheNextOneOfAnotherRepository_NamesIt_AndSwitches(bool byKey) => PagesBench.Run(
        b =>
        {
            b.H.Put(A, new Shop("same"));
            b.H.Put(B, new Shop("same"));
            b.AskCommand(A, "same", "p1");
            b.AskCommand(B, "same", "p2");
        },
        b =>
        {
            b.Open("WorkspaceOpen-app-same");
            Assert.Contains("tools", b.Text(NextButton), StringComparison.Ordinal);
            Assert.Contains("Title same", b.Text(NextButton), StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(b.Text(Note)));

            Press(b, byKey);

            PagesBench.Until(() => b.H.Window.RepositoryPath == B && b.Shows("DetailPermission-p2"), "The workspace of tools");
            Assert.Same(b.H.Detail, b.H.Shell.CurrentViewModel);
            Assert.False(b.Shows("DetailPermission-p1"));
        });

    [Fact]
    [Trait("AC", "next-waiting.detail")]
    public void AnAnswer_MovesNoPage_AndWithNothingLeftThereIsNoButton() => PagesBench.Run(
        b =>
        {
            b.H.Put(A, new Shop("same"), new Shop("a2"));
            b.AskCommand(A, "same", "p1");
            b.AskCommand(A, "a2", "p2");
        },
        b =>
        {
            b.Open("WorkspaceOpen-app-same");
            b.Click("DetailPermissionAllow-p1");
            Assert.Equal("same", b.H.Detail.WorkspaceId);
            Assert.True(b.Shows(NextButton));

            b.Withdraw("p2");
            Assert.False(b.Shows(NextButton));
            Assert.False(string.IsNullOrWhiteSpace(b.Text(None)));
            b.Next();
            Assert.Equal("same", b.H.Detail.WorkspaceId);
            Assert.Same(b.H.Detail, b.H.Shell.CurrentViewModel);
        });

    private static void Press(PagesBench b, bool byKey)
    {
        if (byKey)
        {
            b.Next();
        }
        else
        {
            b.Click(NextButton);
        }
    }

    // ---------- next-waiting.lists ----------

    // Two rows wait, in two repositories; one does not.
    private static void TwoOfThree(PagesBench b)
    {
        b.H.Put(A, new Shop("a1"), new Shop("a2"));
        b.H.Put(B, new Shop("b1"));
        b.AskCommand(A, "a1", "p1");
        b.AskCommand(B, "b1", "p2");
    }

    [Fact]
    [Trait("AC", "next-waiting.lists")]
    public void F8_GoesThroughWhatWaits() => PagesBench.Run(TwoOfThree, b =>
    {
        b.Next();
        PagesBench.Until(() => b.Shows("DetailPermission-p1"), "The first row that waits");
        b.Next();
        PagesBench.Until(() => b.Shows("DetailPermission-p2"), "The next one, of another repository");
        Assert.Equal(B, b.H.Window.RepositoryPath);
        b.Next();
        PagesBench.Until(() => b.Shows("DetailPermission-p1"), "The first one again");
    });

    [Theory]
    [Trait("AC", "next-waiting.lists")]
    [InlineData("NavChat")]
    [InlineData("NavIssues")]
    public void F8_OpensWhatWaits_FromTheOtherPages(string page) => PagesBench.Run(TwoOfThree, b =>
    {
        b.H.Shell.Show(page);
        ViewHost.Drain();

        b.Next();

        PagesBench.Until(() => b.Shows("DetailPermission-p1"), "The first row that waits");
    });

    [Fact]
    [Trait("AC", "next-waiting.lists")]
    public void F8_OpensAChatThatWaits_AfterTheRows_AndGoesOnFromIt()
    {
        var chat = Guid.Empty;
        PagesBench.Run(
            b =>
            {
                chat = b.H.Chat(B, "A question");
                b.Prompt(InboxHub.Ask(chat, "p", "dotnet test", PermissionRisk.Normal));
                b.H.Put(A, new Shop("a1"));
                b.AskCommand(A, "a1", "p1");
            },
            b =>
            {
                b.Next();
                PagesBench.Until(() => b.Shows("DetailPermission-p1"), "The row");
                Assert.Contains("A question", b.Text(NextButton), StringComparison.Ordinal);
                b.Next();
                PagesBench.Until(() => ReferenceEquals(b.H.Shell.CurrentViewModel, b.H.Chats) && b.H.Chats.Selected?.SessionId == chat, "The chat");
                b.Next();
                PagesBench.Until(() => b.Shows("DetailPermission-p1"), "The row again");
            });
    }

    [Theory]
    [Trait("AC", "next-waiting.lists")]
    [InlineData("NavWorkspaces")]
    [InlineData("NavChat")]
    public void F8_WithNothingThatWaits_LeavesThePage(string page) => PagesBench.Run(b => b.H.Put(A, new Shop("a1")), b =>
    {
        b.H.Shell.Show(page);
        ViewHost.Drain();
        var shown = b.H.Shell.CurrentViewModel;

        b.Next();

        Assert.Same(shown, b.H.Shell.CurrentViewModel);
    });
}
