using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>What the kept start times survive: reads that fail or come first, a broken file, and the group's other repositories.</summary>
public sealed class WaitStartsTests : IDisposable
{
    private const string OtherRepo = @"C:\work\other";
    private static readonly DateTimeOffset Seen = Now.AddMinutes(5);

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    // Every test flushes its WaitStarts before it ends: a write that still runs holds a file of this folder.
    public void Dispose()
    {
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private string FilePath => Path.Combine(_data, "wait-starts.json");

    private static void List(ForgeHub hub, params WorkspaceInfo[] workspaces)
    {
        hub.Apply(new RepositoryOpened(Repo, Now));
        hub.Apply(new WorkspacesListed(workspaces, Now));
    }

    private static void Read(ForgeHub hub, ReqView? req, DateTimeOffset at) => hub.Apply(new DetailsRead("w", req, Verify(), at));

    private static DateTimeOffset? Since(ForgeHub hub) => Assert.Single(WorkRows.Of(hub.State)).WaitingSince;

    // A run of the app that saw question a appear.
    private async Task SeeAsync()
    {
        var hub = new ForgeHub(null);
        using var starts = new WaitStarts(hub, _data);
        List(hub, Ws("w"));
        Read(hub, Req(), Now);
        Read(hub, Req([Open("a")]), Seen);
        await starts.FlushAsync();
    }

    [Fact]
    public async Task AReadThatFailed_NeitherEndsAWait_NorCountsAsTheFirstRead()
    {
        var hub = new ForgeHub(null);
        using var starts = new WaitStarts(hub, _data);
        List(hub, Ws("w"));
        hub.Apply(new DetailsFailed("w", "busy", Now));
        Read(hub, Req([Open("was-there")]), Now);
        Assert.Null(Since(hub));

        Read(hub, Req(), Now);
        Read(hub, Req([Open("a")]), Seen);
        hub.Apply(new DetailsFailed("w", "busy", Seen.AddMinutes(1)));
        Read(hub, null, Seen.AddMinutes(2));
        await starts.FlushAsync();

        Assert.Equal(Seen, Since(hub));
    }

    [Fact]
    public async Task TheFile_MayBeReadAfterTheWorkspace_AndAStartThatIsNotNeededAnyMoreGoes()
    {
        await SeeAsync();
        var hub = new ForgeHub(null);
        List(hub, Ws("w"));
        Read(hub, Req([Open("a")]), Now.AddHours(1));

        using (var starts = new WaitStarts(hub, _data))
        {
            await starts.FlushAsync();
            Assert.Equal(Seen, Since(hub));

            hub.Apply(new WorkspacesListed([], Now.AddHours(2)));
            await starts.FlushAsync();
        }

        Assert.Equal("{}", await File.ReadAllTextAsync(FilePath));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("""{"C:\\work\\repo":null}""")]
    public async Task ABrokenFile_IsReplaced(string content)
    {
        Directory.CreateDirectory(_data);
        await File.WriteAllTextAsync(FilePath, content);

        await SeeAsync();

        var hub = new ForgeHub(null);
        using var starts = new WaitStarts(hub, _data);
        await starts.FlushAsync();
        List(hub, Ws("w"));
        Read(hub, Req([Open("a")]), Now.AddHours(1));
        Assert.Equal(Seen, Since(hub));
    }

    [Fact]
    public async Task WhatWasNotReadInThisRun_StaysInTheFile()
    {
        await SeeAsync();
        var other = new ForgeHub(null);
        using (var starts = new WaitStarts(other, _data))
        {
            other.Apply(new RepositoryOpened(OtherRepo, Now));
            other.Apply(new WorkspacesListed([Ws("w")], Now));
            Read(other, Req(), Now);
            Read(other, Req([Open("b")]), Now.AddHours(1));
            await starts.FlushAsync();
        }

        var hub = new ForgeHub(null);
        using var again = new WaitStarts(hub, _data);
        await again.FlushAsync();
        List(hub, Ws("w"));
        Read(hub, Req([Open("a")]), Now.AddHours(2));
        Assert.Equal(Seen, Since(hub));
    }

    [Fact]
    public async Task AQuestionOfAnotherRepositoryOfTheGroup_KeepsItsStart_AlsoWhenTheAppSwitchesThere()
    {
        var hub = new ForgeHub(null);
        using var starts = new WaitStarts(hub, _data);
        List(hub, Ws("w"));
        hub.Apply(new GroupOpened([Repo, OtherRepo], Now));
        ReadOther(Req(), Now);
        ReadOther(Req([Open("a")]), Seen);
        await starts.FlushAsync();
        Assert.Equal(Seen, WorkRows.Of(hub.State, [OtherRepo]).Single().Row.WaitingSince);

        hub.Apply(new RepositoryOpened(OtherRepo, Now.AddHours(1)));
        Assert.Equal(Seen, Since(hub));

        void ReadOther(ReqView req, DateTimeOffset at) => hub.Apply(new RepositoryRead(
            OtherRepo, [Ws("w")], true, at, null, new Dictionary<string, WorkspaceDetail> { ["w"] = Detail("w", req) }, [], at));
    }

    [Fact]
    public async Task ALockedQuestion_AndAManualCaseBeforeVerification_BeginToWaitWhenTheyCanBeHandled()
    {
        var hub = new ForgeHub(null);
        using var starts = new WaitStarts(hub, _data);
        List(hub, Ws("w"));
        Read(hub, Req([Open("a"), Open("b", after: "a")]), Now);
        Read(hub, Req([Open("b", after: "a")]), Seen);
        Assert.Equal(Seen, Since(hub));

        hub.Apply(new DetailsRead("w", Req(), Verify(Manual("m", ok: false, recorded: false)), Seen));
        Assert.Null(Since(hub));
        hub.Apply(new WorkspacesListed([Ws("w", "verify")], Seen.AddMinutes(1)));
        Assert.Equal(Seen.AddMinutes(1), Since(hub));
        await starts.FlushAsync();
    }

    [Fact]
    public async Task OfTwoQuestions_OneWithoutAStart_LeavesTheRowWithoutOne()
    {
        var hub = new ForgeHub(null);
        using var starts = new WaitStarts(hub, _data);
        List(hub, Ws("w"));
        Read(hub, Req([Open("was-there")]), Now);
        Read(hub, Req([Open("was-there"), Open("a")]), Seen);

        Assert.Null(Since(hub));
        await starts.FlushAsync();
    }
}
