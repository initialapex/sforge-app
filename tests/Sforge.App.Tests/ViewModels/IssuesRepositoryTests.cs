using Sforge.App.Core.Cli;
using Sforge.App.Core.Issues;
using Sforge.App.Core.Setup;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.SwitchHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The Issues page while the developer switches between the repositories of a group.</summary>
public sealed class IssuesRepositoryTests : IDisposable
{
    private readonly SwitchHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CliResult<IssueList> Issues(params int[] numbers) =>
        CliResult<IssueList>.Ok(new IssueList("github", [.. numbers.Select(n => IssuesHarness.Issue(n, "Issue " + n))]), string.Empty);

    private IssuesViewModel IssuesPage(FakeIssueSource source) => new(
        _h.Hub, source, new IssueSettings(@"C:\data", new FakeFileSystem()), _h.Localizer, _h.Time, null, _h.Panel, null, _h.Sessions, _h.Sessions, new FakeClaudeAvailability(true), _h.Notifications);

    [Theory]
    [InlineData("create")]
    [InlineData("list")]
    public async Task CreateAndStart_StartsTheAgentWhereTheIssueWasCreated(string held)
    {
        var source = new FakeIssueSource { ListResult = Issues(58, 59) };
        var create = new TaskCompletionSource<CliResult<CreatedIssue>>();
        var list = new TaskCompletionSource<CliResult<IssueList>>();
        source.HeldCreate = held == "create" ? create : null;
        source.HeldList = held == "list" ? list : null;
        var page = IssuesPage(source);
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "Crash";

        var running = page.CreateIssueAndStartCommand.ExecuteAsync(null);
        _h.Switch(B);
        source.HeldList = null;
        await page.ShowAsync();
        create.TrySetResult(source.CreateResult);
        list.TrySetResult(source.ListResult);
        await running;

        var session = Assert.Single(_h.Hub.State.Sessions);
        Assert.Equal((A, true), (session.Repository, session.IsNewTask));
        Assert.Equal((A, Exe(A)), (_h.Claudes[0].Spec.WorkingDirectory, _h.Claudes[0].Spec.SforgeExe));

        // B's page neither selects nor marks its own issue of that number, and the panel does not show A's chat.
        Assert.Null(page.SelectedRow);
        Assert.All(page.Rows, r => Assert.True(r.CanStart));
        Assert.Null(_h.Header.Conversation);
    }

    [Fact]
    public async Task AnIssueCreatedBeforeTheSwitch_IsStartedThere_WhenTheDeveloperIsBack()
    {
        var source = new FakeIssueSource { ListResult = Issues(59), HeldCreate = new() };
        var page = IssuesPage(source);
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "Crash";
        var running = page.CreateIssueAndStartCommand.ExecuteAsync(null);
        _h.Switch(B);
        source.HeldCreate.SetResult(source.CreateResult);
        await running;

        _h.Switch(A);
        await page.ShowAsync();

        Assert.Equal(_h.Claudes[0].SessionId, Assert.Single(page.Rows).SessionId);
        Assert.False(page.IsNewIssueOpen);
    }

    [Fact]
    public async Task ACreateThatFailsAfterTheSwitch_SaysItInTheFormOfItsRepository()
    {
        var source = new FakeIssueSource { HeldCreate = new() };
        var page = IssuesPage(source);
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "Crash";
        var running = page.CreateIssueCommand.ExecuteAsync(null);
        Assert.True(page.IsCreating);

        _h.Switch(B);
        Assert.False(page.IsCreating);
        source.HeldCreate.SetResult(CliResult<CreatedIssue>.Failed("no network"));
        await running;
        Assert.Equal((false, null), (page.IsNewIssueOpen, page.NewIssueErrorText));

        _h.Switch(A);
        Assert.Equal((true, "Crash", false), (page.IsNewIssueOpen, page.NewIssueTitle, page.IsCreating));
        Assert.Contains("no network", page.NewIssueErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public void AHalfWrittenIssue_IsThereAgainAfterTheDeveloperWasElsewhere()
    {
        var page = IssuesPage(new FakeIssueSource());
        page.NewIssueCommand.Execute(null);
        (page.NewIssueTitle, page.NewIssueBody) = ("Crash", "It crashes.");

        _h.Switch(B);
        Assert.Equal((false, string.Empty, string.Empty), (page.IsNewIssueOpen, page.NewIssueTitle, page.NewIssueBody));
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "Slow";

        _h.Switch(A);
        Assert.Equal((true, "Crash", "It crashes."), (page.IsNewIssueOpen, page.NewIssueTitle, page.NewIssueBody));
        _h.Switch(B);
        Assert.Equal((true, "Slow", string.Empty), (page.IsNewIssueOpen, page.NewIssueTitle, page.NewIssueBody));
    }

    [Fact]
    public async Task AStartThatRunsDuringTheSwitch_DoesNotMarkTheIssueOfTheSameNumberElsewhere()
    {
        _h.SendGate = new TaskCompletionSource();
        var source = new FakeIssueSource { ListResult = Issues(58) };
        var page = IssuesPage(source);
        await page.ShowAsync();
        var running = page.StartCommand.ExecuteAsync(page.Rows[0]);
        Assert.Equal("creating", page.Rows[0].StateKey);

        _h.Switch(B);
        await page.ShowAsync();
        Assert.Equal("none", page.Rows[0].StateKey);
        _h.SendGate.SetResult();
        await running;

        Assert.Equal("none", page.Rows[0].StateKey);
        Assert.Null(_h.Header.Conversation);
    }
}
