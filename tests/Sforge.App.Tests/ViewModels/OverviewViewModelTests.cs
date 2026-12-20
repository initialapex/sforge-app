using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>總覽: what waits, the workspaces and the issues of all the group's repositories (overview-page decision).</summary>
public sealed class OverviewViewModelTests : IDisposable
{
    private const string A = GroupHarness.A;
    private const string B = GroupHarness.B;
    private const string C = GroupHarness.C;
    private static readonly DateTimeOffset Now = GroupHarness.Now;

    private readonly GroupHarness _h = new();

    public OverviewViewModelTests()
    {
        _h.Open.Open(GroupHarness.Group);
        _h.Open.Enter(A);
        _h.Hub.Apply(new RepositoryOpened(A, Now));
    }

    private OverviewViewModel Overview => _h.Overview;

    public void Dispose() => _h.Dispose();

    private void ListA(params WorkspaceInfo[] workspaces) => _h.Hub.Apply(new WorkspacesListed(workspaces, Now));

    private OverviewRepository Card(string repository) => Overview.Repositories.Single(r => r.Path == repository);

    [Fact]
    [Trait("AC", "overview.waiting")]
    public void Waiting_HoldsTheItemsOfEveryRepository_StopsFirst_AndCountsLikeTheInboxes()
    {
        ListA(GroupHarness.Ws(A, "a1"));
        _h.Hub.Apply(new DetailsRead("a1", GroupHarness.Asks("a1", 2).Req, null, Now));
        _h.Read(B, [GroupHarness.Ws(B, "b1"), GroupHarness.Ws(B, "b2", "pr")], [GroupHarness.Asks("b1", 1)], merged: ["b2"]);
        _h.Read(C, []);
        var chat = Guid.NewGuid();
        _h.Hub.Apply(new AgentSessionOpened(chat, "b1", "lead", Now) { Repository = B });
        _h.Hub.Apply(new AgentSessionEnded(chat, false, 7, "boom", Now));

        Assert.Equal(
            [("b", InboxSectionKey.Stops), ("a", InboxSectionKey.Decide), ("b", InboxSectionKey.Decide), ("b", InboxSectionKey.Close)],
            Overview.Waiting.Select(w => (w.Repository, w.Section)));
        Assert.Equal(["Title b1", "Title a1", "Title b1", "Title b2"], Overview.Waiting.Select(w => w.Title));
        Assert.Equal(["agent 停下來了", "要你決定", "要你決定", "可以收尾"], Overview.Waiting.Select(w => w.KindText));
        Assert.True(Overview.Waiting[0].IsError);
        Assert.Contains("7", Overview.Waiting[0].Detail, StringComparison.Ordinal);
        Assert.Contains("2", Overview.Waiting[1].Detail, StringComparison.Ordinal);
        Assert.Equal("OverviewWaiting-a-decide-a1", Overview.Waiting[1].AutomationId);
        Assert.Equal(5, Overview.WaitingCount);
        Assert.Equal((2, 3, 0), (Card(A).WaitingCount, Card(B).WaitingCount, Card(C).WaitingCount));
        Assert.Equal(5, _h.Shell.NavigationItems.Single(i => i.AutomationId == "NavOverview").Count);
        Assert.Equal(2, _h.Shell.NavigationItems.Single(i => i.AutomationId == "NavInbox").Count);

        _h.Hub.Apply(new AgentFailureDismissed(chat, Now));
        _h.Read(B, [GroupHarness.Ws(B, "b1")], [GroupHarness.Asks("b1", 0)]);

        Assert.Equal(["Title a1"], Overview.Waiting.Select(w => w.Title));
        Assert.Equal(2, _h.Shell.NavigationItems.Single(i => i.AutomationId == "NavOverview").Count);
    }

    [Fact]
    [Trait("AC", "overview.lists")]
    public void Workspaces_AreOrderedByWhatTheirAgentDoes_AndLongListsAreCut()
    {
        ListA(
            GroupHarness.Ws(A, "a-idle", at: Now.AddHours(-1)),
            GroupHarness.Ws(A, "a-run", activity: AgentActivity.Running, at: Now.AddMinutes(-3)));
        _h.Read(B, [
            GroupHarness.Ws(B, "b-wait", activity: AgentActivity.Waiting, at: Now.AddMinutes(-9)),
            GroupHarness.Ws(B, "b-run", activity: AgentActivity.Running, at: Now.AddMinutes(-1)),
            .. Enumerable.Range(1, 6).Select(i => GroupHarness.Ws(B, "b-more" + i, at: Now.AddDays(-i))),
        ]);

        Assert.Equal(["b-run", "a-run", "b-wait", "a-idle", "b-more1"], Overview.Workspaces.Take(5).Select(w => w.Id));
        Assert.Equal((OverviewViewModel.WorkspacesShown, 10), (Overview.Workspaces.Count, Overview.WorkspaceCount));
        Assert.Equal(("b", SessionActivity.Working), (Overview.Workspaces[0].Repository, Overview.Workspaces[0].Activity));
        Assert.Equal("OverviewWorkspace-b-b-run", Overview.Workspaces[0].AutomationId);

        Overview.ShowAllWorkspacesCommand.Execute(null);
        Assert.Equal(10, Overview.Workspaces.Count);
    }

    [Fact]
    [Trait("AC", "overview.lists")]
    public async Task Issues_AreMergedByTheirTime_AndARepositoryThatFailsIsNamed()
    {
        _h.Issues.Set(A, (1, "old", Now.AddDays(-2)), (2, "new", Now.AddMinutes(-5)));
        _h.Issues.Set(B, (1, "middle", Now.AddHours(-1)));
        _h.Issues.Results[C] = CliResult<IssueList>.Failed("gh is not logged in");

        await Overview.ShowAsync();

        Assert.Equal([("a", 2), ("b", 1), ("a", 1)], Overview.Issues.Select(i => (i.Repository, i.Number)));
        Assert.Equal((3, "OverviewIssue-b-1"), (Overview.IssueCount, Overview.Issues[1].AutomationId));
        Assert.Equal("讀不到 c 的 issue：gh is not logged in", Overview.IssuesError);

        var opened = new List<OverviewTarget>();
        Overview.OpenRequested += (_, target) => opened.Add(target);
        Overview.Issues[1].OpenCommand.Execute(null);
        Assert.Equal([new IssueTarget(B, 1)], opened);
    }

    [Fact]
    [Trait("AC", "overview.lists")]
    public void ARepositoryThatCannotBeRead_SaysWhyOnItsCard_AndTheRestCounts()
    {
        ListA(GroupHarness.Ws(A, "a1"));
        Assert.Contains("b", Overview.Note, StringComparison.Ordinal);
        Assert.Equal("讀取中…", Card(B).StateText);

        _h.Files.Files.Remove(B + @"\.sforge.json");
        _h.Read(B, [], error: "failed");
        _h.Files.Directories.Remove(C);
        _h.Read(C, [], error: "failed");

        Assert.Equal((false, true, true), (Card(A).IsUnreadable, Card(B).IsUnreadable, Card(C).IsUnreadable));
        Assert.Equal((false, true), (Card(B).IsMissing, Card(C).IsMissing));
        Assert.Equal("讀不到：這個 repo 還沒啟用 sforge", Card(B).StateText);
        Assert.Equal("讀不到：找不到資料夾", Card(C).StateText);
        Assert.Equal("不含讀不到的 b、c", Overview.Note);
        Assert.Equal(1, Overview.WorkspaceCount);
        Assert.True(Card(A).IsCurrent);
    }

    [Fact]
    [Trait("AC", "overview.lists")]
    public async Task Refresh_ReadsEveryRepositoryAndItsIssuesAgain()
    {
        await Overview.RefreshCommand.ExecuteAsync(null);

        Assert.Equal((1, 1), (_h.Feeds[B].Refreshes, _h.Feeds[C].Refreshes));
        Assert.Equal([A, B, C], _h.Issues.Read.Order());
    }

    [Fact]
    [Trait("AC", "references.which")]
    public void TheLineAboutTheAgents_NamesTheOthers_OrSaysTheSwitchIsOff()
    {
        _h.Files.Files[B + @"\.sforge.json"] = """{"baseBranch":"develop"}""";
        _h.Hub.Apply(new ListStarted(Now));
        Assert.Equal("agent 可讀：b、c（develop 的最新版，唯讀）", Overview.AgentsReadText);

        _h.Open.Open(GroupHarness.Group with { AgentsRead = false });

        Assert.Equal("agent 只能讀自己的 repo", Overview.AgentsReadText);
    }

    [Fact]
    [Trait("AC", "overview.lists")]
    public void RepositoriesOfTheSameName_AreToldApartByTheirParentFolder()
    {
        const string other = @"C:\old\a";
        _h.Files.Directories.Add(other);

        _h.Open.Open(GroupHarness.Group with { Folders = [A, other, B] });

        Assert.Equal(["work/a", "old/a", "b"], Overview.Repositories.Select(r => r.Key));
    }
}
