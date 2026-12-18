using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>WorkspacesCount shows only when there is a number: not 0 for a failed or too old archive list.</summary>
public sealed class WorkspacesCountTests
{
    private const string Repo = @"C:\work\repo";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 17, 22, 30, 0, TimeSpan.FromHours(8)));
    private readonly ForgeHub _hub = new(null);
    private readonly FakeArchiveReader _archive = new();

    public WorkspacesCountTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, _time.GetUtcNow()));
        _hub.Apply(new WorkspacesListed(
            [new WorkspaceInfo("w1", "Title", "feat", "implement", "feat/w1", Repo + @"\.claude\worktrees\w1", AgentActivity.Idle, null)],
            _time.GetUtcNow()));
    }

    private WorkspacesViewModel Create() =>
        new(_hub, new FakeWorkspaceSource(), new Localizer(AppLocale.TraditionalChinese), _time, new FakeWorkspaceOpener(), null, _archive, new FakeLinkOpener());

    public static TheoryData<string> Failures => ["failed", "tooOld"];

    [Theory]
    [MemberData(nameof(Failures))]
    [Trait("AC", "finished.states")]
    public void AFailedOrTooOldArchiveList_HidesTheCount_AndTheLiveListShowsItAgain(string failure)
    {
        _archive.ListResult = failure == "tooOld"
            ? CliResult<IReadOnlyList<ArchivedTask>>.TooOld("Unknown command 'archive'.")
            : CliResult<IReadOnlyList<ArchivedTask>>.Failed("sforge archive list exited with code 1.");
        var page = Create();
        Assert.True(page.IsCountShown);

        page.ShowFinished = true;

        Assert.NotNull(page.ErrorText);
        Assert.False(page.IsCountShown);

        page.ShowFinished = false;
        Assert.True(page.IsCountShown);
        Assert.Equal(1, page.Count);
    }

    [Fact]
    [Trait("AC", "finished.states")]
    public void AnEmptyArchive_ShowsTheCountZero()
    {
        var page = Create();

        page.ShowFinished = true;

        Assert.True(page.IsCountShown);
        Assert.Equal(0, page.Count);
    }

    [Fact]
    [Trait("AC", "finished.states")]
    public void WhileTheFirstArchiveListRuns_TheCountIsHidden()
    {
        _archive.ListGate = new TaskCompletionSource<CliResult<IReadOnlyList<ArchivedTask>>>();
        var page = Create();

        page.ShowFinished = true;

        Assert.False(page.IsCountShown);
    }
}
