using Sforge.App.Core.Bridge;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.SwitchHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The Issues page of a group: one list of what is read of each repository on its own.</summary>
public sealed class IssuesGroupTests : IDisposable
{
    private const string C = @"C:\work\c";

    private readonly SwitchHarness _h = new();
    private readonly HeldGroupIssues _issues = new();
    private readonly SettableGroup _group = new(new RepositoryGroup("g1", "work", [A, B]));
    private readonly List<OpenTarget> _opened = [];
    private readonly IssuesViewModel _page;

    public IssuesGroupTests()
    {
        _issues.Set(A, Issue(1, 20, "bug"), Issue(59, 90));
        _issues.Set(B, Issue(1, 10), Issue(59, 40, "bug"));
        _page = _issues.Page(_h, _group);
        _page.OpenRequested += (_, target) => _opened.Add(target);
    }

    public void Dispose() => _h.Dispose();

    private static IssueSummary Issue(int number, int minutesAgo, params string[] labels) =>
        IssuesHarness.Issue(number, "Issue " + number, labels, minutesAgo: minutesAgo);

    private static CliResult<IssueList> TooOld => CliResult<IssueList>.TooOld("unknown command");

    private string[] Keys => [.. _page.Rows.Select(r => r.Key)];

    private IssueRowViewModel Row(string key) => _page.Rows.Single(r => r.Key == key);

    private RepositoryChoice Filter(string label) => _page.RepositoryFilters.Single(f => f.Label == label);

    [Fact]
    public async Task ASlowRepository_DoesNotHoldBackTheOthers()
    {
        var slow = _issues.Held[B] = new();
        var reading = _page.ShowAsync();
        Assert.Equal(["a-1", "a-59"], Keys);
        Assert.False(_page.IsLoading);
        Assert.False(_page.IsListFaded);
        Assert.Equal("正在更新…", _page.RefreshText);

        slow.SetResult(_issues.Results[B]);
        await reading;
        Assert.Equal(["b-1", "a-1", "b-59", "a-59"], Keys);
        Assert.Equal("剛剛更新", _page.RefreshText);
    }

    [Fact]
    public async Task AnEmptyRepository_DoesNotSayThereAreNone_WhileAnotherIsRead()
    {
        _issues.Set(A);
        var slow = _issues.Held[B] = new();
        var reading = _page.ShowAsync();
        Assert.True(_page.IsLoading);
        Assert.False(_page.IsEmpty);

        slow.SetResult(HeldGroupIssues.Listed());
        await reading;
        Assert.True(_page.IsEmpty);
        Assert.Contains("這些 repo 都沒有", _page.EmptyText, StringComparison.Ordinal);

        _page.RepositoryFilter = Filter("a");
        Assert.Equal(_h.Localizer.Get("issues.empty"), _page.EmptyText);
    }

    [Fact]
    public async Task ARepositoryThatFails_SaysWhy_AndWhatStillShowsOfIt()
    {
        _issues.Results[B] = CliResult<IssueList>.Failed("not logged in.");
        await _page.ShowAsync();
        var line = Assert.Single(_page.ErrorLines);
        Assert.Equal(("IssuesError-b", "無法讀取 b 的 issue：not logged in。其他 repo 的 issue 在下面。"), (line.AutomationId, line.Text));
        Assert.Null(_page.ErrorText);

        _page.RepositoryFilter = Filter("a");
        Assert.Empty(_page.ErrorLines);
        _page.RepositoryFilter = Filter("b");
        Assert.Equal("無法讀取 b 的 issue：not logged in。", Assert.Single(_page.ErrorLines).Text);

        _page.RepositoryFilter = _page.RepositoryFilters[0];
        _issues.Results[A] = CliResult<IssueList>.Failed("no network");
        await _page.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(["a-1", "a-59"], Keys);
        Assert.Equal("無法讀取 a 的 issue：no network。下面是 04:00 讀到的。", _page.ErrorLines[0].Text);
        Assert.True(_page.IsListFaded);
    }

    [Fact]
    public async Task ACliThatIsTooOld_IsALine_UntilAllAre()
    {
        _issues.Results[B] = TooOld;
        await _page.ShowAsync();
        Assert.False(_page.IsTooOld);
        Assert.Equal("IssuesError-b", Assert.Single(_page.ErrorLines).AutomationId);
        Assert.Equal(["a-1", "a-59"], Keys);

        _issues.Results[A] = TooOld;
        await _page.RefreshCommand.ExecuteAsync(null);
        Assert.True(_page.IsTooOld);
        Assert.Empty(_page.ErrorLines);
        Assert.False(_page.IsListShown);
    }

    [Fact]
    public async Task TheFilters_WorkTogether()
    {
        await _page.ShowAsync();
        _page.FilterByLabelCommand.Execute("bug");
        Assert.Equal(["a-1", "b-59"], Keys);
        _page.RepositoryFilter = Filter("b");
        Assert.Equal(["b-59"], Keys);
        Assert.Equal("1 / 2", _page.CountText);
        _page.SearchText = "#1";
        Assert.True(_page.IsNoMatch);

        // A combo box gives up its choice while it gets other items.
        _page.RepositoryFilter = null;
        _page.SearchText = string.Empty;
        Assert.Equal(["b-59"], Keys);
    }

    [Fact]
    public async Task OnlyMine_IsRememberedForEachRepository()
    {
        var files = new FakeFileSystem();
        var page = _issues.Page(_h, _group, files);
        await page.ShowAsync();
        _issues.Lists.Clear();
        page.MineOnly = true;
        Assert.Equal([(A, true), (B, true)], _issues.Lists);

        Assert.True(_issues.Page(_h, _group, files).MineOnly);
        Assert.False(_issues.Page(_h, new SettableGroup(new RepositoryGroup("g2", "other", [A, C])), files).MineOnly);
    }

    [Fact]
    public async Task TheSelectedIssue_IsThatOfItsRepository()
    {
        await _page.ShowAsync();
        _page.SelectedRow = Row("a-1");
        _page.SelectedRow = Row("b-1");
        Assert.Equal([(A, 1), (B, 1)], _issues.Shows);
        Assert.StartsWith("b · #1", _page.DetailNumberText, StringComparison.Ordinal);

        await _page.RefreshCommand.ExecuteAsync(null);
        Assert.Same(Row("b-1"), _page.SelectedRow);
        Assert.Equal(2, _issues.Shows.Count);
    }

    [Fact]
    public async Task ASwitchWithinTheGroup_LeavesThePageAsItIs()
    {
        await _page.ShowAsync();
        _page.SelectedRow = Row("b-1");
        _page.RepositoryFilter = Filter("b");
        _page.SearchText = "Issue";
        _issues.Lists.Clear();
        _h.Switch(B);
        Assert.Equal(["b-1", "b-59"], Keys);
        Assert.Same(Row("b-1"), _page.SelectedRow);
        Assert.Equal("Issue", _page.SearchText);
        Assert.Empty(_issues.Lists);
    }

    [Fact]
    public async Task AStart_MarksOnlyTheIssueOfItsRepository_AndOpensItsChat()
    {
        _h.SendGate = new TaskCompletionSource();
        await _page.ShowAsync();
        var running = _page.StartCommand.ExecuteAsync(Row("b-1"));
        Assert.Equal(("creating", "none"), (Row("b-1").StateKey, Row("a-1").StateKey));
        _h.SendGate.SetResult();
        await running;

        var claude = Assert.Single(_h.Claudes);
        Assert.Equal(B, claude.Spec.WorkingDirectory);
        Assert.Equal(((Guid?)claude.SessionId, (Guid?)null), (Row("b-1").SessionId, Row("a-1").SessionId));
        Assert.Equal([new ChatTarget(B, claude.SessionId, ChatFocus.Composer)], _opened);
    }

    [Fact]
    public async Task TheWorkspaceOfAnIssue_OpensInItsRepository()
    {
        _issues.Set(B, Issue(1, 10) with { Workshop = Id });
        await _page.ShowAsync();
        Assert.True(Row("b-1").IsWorkspaceShown);
        await _page.ActCommand.ExecuteAsync(Row("b-1"));
        Assert.Equal([new WorkspaceTarget(B, Id)], _opened);
    }

    [Fact]
    public async Task ANewIssue_IsSelected_AlsoWhenTheFiltersHidIt()
    {
        await _page.ShowAsync();
        _page.RepositoryFilter = Filter("a");
        _page.SearchText = "nothing";
        _page.NewIssueCommand.Execute(null);
        Assert.Equal("a（目前）", _page.NewIssueRepository!.Label);
        _page.NewIssueRepository = _page.NewIssueRepositories.Single(r => r.Path == B);
        _page.NewIssueTitle = "New";
        await _page.CreateIssueCommand.ExecuteAsync(null);

        Assert.Equal((B, "New"), Assert.Single(_issues.Created));
        Assert.Equal("b-59", _page.SelectedRow!.Key);
        Assert.Equal((string.Empty, _page.RepositoryFilters[0]), (_page.SearchText, _page.RepositoryFilter));
        Assert.Equal("已在 b 建立 #59", _h.Notifications.WithAction[^1].Message);
        Assert.False(_page.IsNewIssueOpen);
    }

    [Fact]
    public async Task ARepositoryThatJoins_IsReadAlone_AndOneThatLeavesTakesItsIssuesAlong()
    {
        await _page.ShowAsync();
        _issues.Set(C, Issue(3, 1));
        _issues.Lists.Clear();
        _group.Open(new RepositoryGroup("g1", "work", [B, C]));
        Assert.Equal([(C, false)], _issues.Lists);
        Assert.Equal(["c-3", "b-1", "b-59"], Keys);
        Assert.Equal(["所有 repo", "b", "c"], _page.RepositoryFilters.Select(f => f.Label));
    }

    [Fact]
    public async Task AnotherGroup_StartsThePageOver_AndDropsWhatWasOnItsWay()
    {
        var slow = _issues.Held[B] = new();
        var reading = _page.ShowAsync();
        _page.NewIssueCommand.Execute(null);
        _page.NewIssueTitle = "Crash";
        _group.Open(new RepositoryGroup("g2", "other", [B]));
        Assert.Empty(_page.Rows);
        Assert.Equal((false, string.Empty), (_page.IsNewIssueOpen, _page.NewIssueTitle));

        slow.SetResult(_issues.Results[B]);
        await reading;
        Assert.Empty(_page.Rows);
    }
}
