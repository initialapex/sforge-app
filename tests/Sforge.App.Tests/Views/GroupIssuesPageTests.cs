using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>The Issues page with the issues of every repository of the group, and the way from an issue to its work.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class GroupIssuesPageTests
{
    private static void IssuesOfTwo(AppBench b)
    {
        b.Issues.Set(A, (1, "Crash on start", Now.AddHours(-2)));
        b.Issues.Set(B, (7, "Slow list", Now.AddHours(-1)), (8, "Wrong color", Now.AddHours(-3)));
        b.Issues.Results[C] = CliResult<IssueList>.Failed("not logged in");
        b.Issues.Bodies[(B, 7)] = "The list needs ten seconds.";
    }

    // ---------- issues.group-list ----------

    [Fact]
    [Trait("AC", "issues.group-list")]
    public void OneListHasTheIssuesOfAllRepositories() => InGroup(IssuesOfTwo, b =>
    {
        b.Click("NavIssues");
        b.WaitFor("IssueRow-tools-7");
        Assert.Equal(["IssueRow-tools-7", "IssueRow-app-1", "IssueRow-tools-8"], b.Ids("IssueRow-"));
        Assert.Equal("tools", b.Text("IssueRepo-tools-7"));
        Assert.Equal("app", b.Text("IssueRepo-app-1"));
        Assert.Contains("not logged in", b.Text("IssuesError-docs"), StringComparison.Ordinal);

        b.Pick("IssuesRepoFilterComboBox", "tools");
        Assert.Equal(["IssueRow-tools-7", "IssueRow-tools-8"], b.Ids("IssueRow-"));
    });

    [Fact]
    [Trait("AC", "issues.group-list")]
    public void AnIssueOfAnotherRepository_IsReadWithoutSwitching() => InGroup(IssuesOfTwo, b =>
    {
        b.Click("NavIssues");
        b.WaitFor("IssueRow-tools-7");
        b.Click("IssueTitle-tools-7");
        Until(() => b.Shows("IssueDetailBody"), "The body of the issue");
        Assert.Equal("Slow list", b.Text("IssueDetailTitle"));
        Assert.Contains("The list needs ten seconds.", b.Text("IssueDetailBody"), StringComparison.Ordinal);
        Assert.Equal("app", b.Repository);
    });

    [Fact]
    [Trait("AC", "issues.group-list")]
    public void ANewIssue_GoesToThePickedRepository() => InGroup(IssuesOfTwo, b =>
    {
        b.Click("NavIssues");
        b.WaitFor("IssueRow-tools-7");
        b.Click("IssuesNew");
        b.Pick("NewIssueRepoComboBox", "tools");
        b.Type("NewIssueTitle", "Add a filter");
        b.Click("NewIssueCreate");
        Until(() => b.Issues.Created.Count == 1, "The new issue");
        Assert.Equal((B, "Add a filter"), b.Issues.Created[0]);
    });

    [Fact]
    [Trait("AC", "issues.group-list")]
    public void ASingleRepository_HasNoRepositoryNames() => Alone(IssuesOfTwo, b =>
    {
        b.WaitFor("HomePage");
        b.Click("NavIssues");
        b.WaitFor("IssueRow-1");
        Assert.Equal(["IssueRow-1"], b.Ids("IssueRow-"));
        Assert.Empty(b.Ids("IssueRepo-"));
        Assert.False(b.Shows("IssuesRepoFilterComboBox"));
        b.Click("IssuesNew");
        Assert.True(b.Shows("NewIssueTitle"));
        Assert.False(b.Shows("NewIssueRepoComboBox"));
    });

    // ---------- issues.start ----------

    [Fact]
    [Trait("AC", "issues.start")]
    public void WorkOnAnIssue_ShowsItsChatBesideTheList() => Alone(IssuesOfTwo, b =>
    {
        b.Click("NavIssues");
        b.WaitFor("IssueRow-1");
        b.Click("IssueStart-1");

        b.WaitForRightChat("Crash on start");
        var claude = Assert.Single(b.Claudes);
        Assert.Equal([NewTaskPrompt.ComposeForIssue(1, "Crash on start")], claude.Sent);
        Assert.True(b.IsSelected("NavWorkspaces"));
        Assert.True(b.IsSelected($"PendingRow-{claude.SessionId:D}"));
    });

    [Fact]
    [Trait("AC", "issues.start")]
    public void WorkOnAnIssueOfAnotherRepository_MakesItTheCurrentOne() => InGroup(IssuesOfTwo, b =>
    {
        b.Click("NavIssues");
        b.WaitFor("IssueRow-tools-7");
        b.Click("IssueStart-tools-7");

        b.WaitForRightChat("Slow list");
        var claude = Assert.Single(b.Claudes);
        Assert.Equal(B, claude.Spec.WorkingDirectory);
        Assert.Equal("tools", b.Repository);
        Assert.True(b.IsSelected($"PendingRow-tools-{claude.SessionId:D}"));
    });

    [Fact]
    [Trait("AC", "issues.start")]
    public void AStartThatFails_StaysOnTheIssues_AndSaysWhy() => InGroup(IssuesOfTwo, b =>
    {
        b.StartError = new InvalidOperationException("claude is gone");
        b.Click("NavIssues");
        b.WaitFor("IssueRow-app-1");
        b.Click("IssueStart-app-1");
        Until(() => b.Text("IssueRow-app-1").Contains("claude is gone", StringComparison.Ordinal), "The reason on the row");
        Assert.True(b.IsSelected("NavIssues"));
        Assert.True(b.Shows("IssuesList"));
    });
}
