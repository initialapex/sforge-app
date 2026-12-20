using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>The sources follow the repository that was opened last, whatever its path is spelled like and however slow the one before was.</summary>
public sealed class RepositorySwitchSourcesTests : IDisposable
{
    private static readonly DateTimeOffset T0 = InboxFixture.Now;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly ForgeHub _hub = new(null);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task AnOlderOpenThatEndsLast_DoesNotTakeTheMergeChecksBack()
    {
        var slow = Directory.CreateDirectory(Path.Combine(_root, "slow")).FullName;
        var quick = Directory.CreateDirectory(Path.Combine(_root, "quick")).FullName;

        // Settings of this size are still being read when the next repository is open.
        File.WriteAllText(Path.Combine(slow, ".sforge.json"), "{" + new string(' ', 40_000_000) + "}");
        var git = new GatedGitRunner();
        using var source = new MergeSource(_hub, git, new FakeTimeProvider(T0));

        var older = source.OpenAsync(slow);
        _hub.Apply(new RepositoryOpened(quick, T0));
        await source.OpenAsync(quick);
        await older;
        _hub.Apply(new WorkspacesListed([InboxFixture.Ws("w", "pr")], T0));
        await source.CheckAsync();

        Assert.NotEmpty(git.Requests);
        Assert.All(git.Requests, r => Assert.Equal(quick, r.WorkingDirectory));
        Assert.Equal(["w"], _hub.State.Merged);
    }

    [Theory]
    [InlineData(@"C:\work\a\")]
    [InlineData(@"c:\WORK\a")]
    public void TheSameFolderSpelledAnotherWay_DoesNotOpenTheRepositoryAgain(string spelling)
    {
        _hub.Apply(new RepositoryOpened(@"C:\work\a", T0));
        _hub.Apply(new WorkspacesListed([InboxFixture.Ws("w")], T0));

        _hub.Apply(new RepositoryOpened(spelling, T0));

        Assert.Equal("w", Assert.Single(_hub.State.Workspaces).Id);
    }

    [Fact]
    public async Task TheListOfAFolderSpelledAnotherWay_IsTheRepositorys()
    {
        using var source = new WorkspaceSource(_hub, new FakeProcessRunner(), new Watcher(), new FakeTimeProvider(T0));
        await source.OpenAsync(@"C:\work\a", "sforge.exe");
        var opened = 0;
        _hub.Changed += (_, e) => opened += e.Input is RepositoryOpened ? 1 : 0;

        await source.OpenAsync(@"C:\work\a\", "sforge.exe");

        Assert.Equal(0, opened);
    }

    private sealed class Watcher : IRepositoryWatcher
    {
        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public void Watch(string repository, IReadOnlyList<string> worktrees)
        {
        }

        public void Dispose()
        {
        }
    }
}
