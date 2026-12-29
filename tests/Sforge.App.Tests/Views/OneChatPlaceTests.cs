using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>What the start page and the wide workspaces page took the place of: 總覽 and the chat panel at the right edge.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class OneChatPlaceTests
{
    private static void OneAsks(AppBench b)
    {
        b.Put(A, new BenchWork("w1"));
        b.AskIn(A, "w1", "q1", "Which port?");
    }

    // ---------- chat.no-panel ----------

    [Fact]
    [Trait("AC", "chat.no-panel")]
    public void NoPageHasAChatPanel() => Alone(OneAsks, b =>
    {
        foreach (var page in (string[])["NavWorkspaces", "NavIssues", "NavNotes", "NewTaskButton"])
        {
            b.Click(page);
            Assert.Empty(b.Ids("ChatPanel"));
        }
    });

    [Fact]
    [Trait("AC", "chat.no-panel")]
    public void TheChatOnTheRight_HasTheWholeQuestion() => Alone(OneAsks, b =>
    {
        b.Click("NavWorkspaces");
        b.Click("WorkspaceOpen-w1");
        b.WaitFor("DetailWaitCard");
        b.Click("DetailShowChat");
        b.WaitForRightChat(TalkOf(A, "w1"));

        var ask = b.RightChat.Ask("q1");
        Assert.NotNull(ask);
        Assert.Null(ask.LeftText);
        var question = Assert.Single(ask.Questions);
        Assert.Equal("Which port?", question.Question);
        Assert.Equal(["first", "second"], question.Options.Select(o => o.Label));
    });

    // ---------- overview.removed ----------

    [Fact]
    [Trait("AC", "overview.removed")]
    public void NoPageIsAnOverview() => InGroup(OneAsks, b =>
    {
        foreach (var page in (string?[])[null, "NavWorkspaces", "NavIssues", "NavChat", "NavNotes", "NewTaskButton"])
        {
            if (page is not null)
            {
                b.Click(page);
            }

            Assert.Empty(b.Ids("Overview"));
            Assert.Empty(b.Ids("NavOverview"));
        }
    });

    [Fact]
    [Trait("AC", "overview.removed")]
    public void TheRepositoryMenuKeepsTheGroup() => InGroup(OneAsks, b =>
    {
        b.WaitFor("HomePage");
        var menu = b.RepoMenu.Split('\n');
        Assert.Contains("RepoMenuRepo-app: app, 1 件等你", menu);
        Assert.Contains("RepoMenuRepo-tools: tools", menu);
        Assert.Contains("RepoMenuRepo-docs: docs", menu);
        Assert.Contains(menu, line => line.StartsWith("RepoMenuEditGroup:", StringComparison.Ordinal));
        Assert.Contains(menu, line => line.StartsWith("RepoMenuAgentReads:", StringComparison.Ordinal) && line.Contains("tools", StringComparison.Ordinal));
    });

    [Fact]
    [Trait("AC", "overview.removed")]
    public void ANotice_OpensWhatWaitsBesideTheList() => InGroup(
        b =>
        {
            b.Put(A, new BenchWork("a1"));
            b.Put(B, new BenchWork("b1"));
        },
        b =>
        {
            b.AskIn(B, "b1", "q1");
            b.Pass(TimeSpan.FromSeconds(3));
            b.Windows.Click(Assert.Single(b.Windows.Popped));

            b.WaitFor("DetailWaitCard");
            Assert.Equal(TitleOf(B, "b1"), b.Text("DetailTitle"));
            Assert.Equal("tools", b.Repository);
            Assert.True(b.IsSelected("NavWorkspaces"));
            Assert.True(b.IsSelected("WorkspaceRow-tools-b1"));
            Assert.True(b.Shows("WorkspaceRow-app-a1"));
        });
}
