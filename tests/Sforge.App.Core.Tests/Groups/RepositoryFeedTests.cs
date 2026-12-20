using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>A feed reads one repository with the same sources as the current one and fills its slice (group-feeds decision).</summary>
public sealed class RepositoryFeedTests
{
    private const string A = @"C:\work\a";
    private const string B = @"C:\work\b";
    private const string Exe = @"C:\t\sforge.exe";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly ForgeHub _hub = new(null);
    private readonly FakeProcessRunner _runner = new();
    private readonly Watcher _watcher = new();

    public RepositoryFeedTests()
    {
        _hub.Apply(new GroupOpened([A, B], InboxFixture.Now));
        _hub.Apply(new RepositoryOpened(A, InboxFixture.Now));
    }

    private RepositoryFeed Feed(string? exe = Exe) =>
        new(_hub, B, _ => Task.FromResult(exe), _runner, _watcher, TimeProvider.System);

    private static string List(string id) =>
        """{"exitCode":0,"message":"","data":{"workshops":[{"id":"ID","title":"T","type":"feat","phase":"spec","branch":"feat/x","path":"C:\\work\\b\\.claude\\worktrees\\x","state":"idle"}]}}"""
            .Replace("ID", id, StringComparison.Ordinal);

    private async Task UntilAsync(Func<HubState, bool> met)
    {
        var deadline = DateTime.UtcNow + Limit;
        while (!met(_hub.State))
        {
            Assert.True(DateTime.UtcNow < deadline, "The hub did not get there in time.");
            await Task.Delay(10);
        }
    }

    private Task UntilListedAsync(string id) => UntilAsync(s => s.In(B)!.Workspaces.Any(w => w.Id == id));

    [Fact]
    [Trait("AC", "group-hub.feeds")]
    public async Task Open_ListsTheRepository_AndAFileEventListsItAgain()
    {
        var id = "b1";
        _runner.On(r => r.FileName == Exe && r.Arguments.Contains("list"), _ => FakeProcessRunner.Exited(0, List(id)));
        using var feed = Feed();

        await feed.OpenAsync();
        await UntilListedAsync("b1");
        Assert.Empty(_hub.State.Workspaces);
        Assert.Equal(A, _hub.State.RepositoryPath);

        id = "b2";
        _watcher.Raise();
        await UntilListedAsync("b2");

        id = "b3";
        await feed.RefreshAsync();
        await UntilListedAsync("b3");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("AC", "group-hub.feeds")]
    public async Task ARepositoryThatCannotBeRead_SaysWhyInItsSlice(bool withoutExe)
    {
        _runner.On(r => r.FileName == Exe, FakeProcessRunner.Exited(1, string.Empty, "not a git repository"));
        using var feed = Feed(withoutExe ? null : Exe);

        await feed.OpenAsync();

        await UntilAsync(s => s.In(B)!.Error is { Length: > 0 });
        Assert.Null(_hub.State.Error);
    }

    [Fact]
    [Trait("AC", "group-hub.feeds")]
    public async Task AfterDispose_NothingIsReadAnyMore()
    {
        _runner.On(r => r.FileName == Exe, _ => FakeProcessRunner.Exited(0, List("b1")));
        var feed = Feed();
        await feed.OpenAsync();
        await UntilListedAsync("b1");

        feed.Dispose();

        Assert.True(_watcher.Disposed);
        await feed.RefreshAsync();
    }

    private sealed class Watcher : IRepositoryWatcher
    {
        public event EventHandler? Changed;

        public bool Disposed { get; private set; }

        public void Watch(string repository, IReadOnlyList<string> workspacePaths)
        {
        }

        public void Raise() => Changed?.Invoke(this, EventArgs.Empty);

        public void Dispose() => Disposed = true;
    }
}
