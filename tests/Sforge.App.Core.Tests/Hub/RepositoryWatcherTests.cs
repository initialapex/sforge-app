using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The real watcher on a temporary repository folder (file-events decision).</summary>
public sealed class RepositoryWatcherTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(2);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-watch-" + Guid.NewGuid().ToString("N"));
    private readonly string _w1;
    private readonly RepositoryWatcher _watcher = new();
    private int _events;

    public RepositoryWatcherTests()
    {
        _w1 = Path.Combine(_root, "wt", "w1");
        Directory.CreateDirectory(Path.Combine(_w1, ".sforge", "sessions"));
        Directory.CreateDirectory(Path.Combine(_w1, ".sforge", "scratch"));
        Directory.CreateDirectory(Path.Combine(_w1, "src"));
        File.WriteAllText(Path.Combine(_root, ".sforge.json"), """{ "version": 1, "worktreeRoot": "wt" }""");
        File.WriteAllText(Path.Combine(_w1, ".sforge", "req.md"), "first");

        _watcher.Changed += (_, _) => Interlocked.Increment(ref _events);
        _watcher.Watch(_root, [_w1]);
    }

    public void Dispose()
    {
        _watcher.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temporary folder left behind does no harm.
        }
    }

    [Fact]
    [Trait("AC", "workspaces.file-watch")]
    public async Task SessionStateWrittenByRename_IsSeen()
    {
        var sessions = Path.Combine(_w1, ".sforge", "sessions");
        File.WriteAllText(Path.Combine(sessions, "s.json.tmp"), """{ "state": "running" }""");
        File.Move(Path.Combine(sessions, "s.json.tmp"), Path.Combine(sessions, "s.json"));

        Assert.True(await Seen(), "no event after sessions/s.json was written");
    }

    [Fact]
    [Trait("AC", "workspaces.file-watch")]
    public async Task ReqFileRewritten_IsSeen()
    {
        File.WriteAllText(Path.Combine(_w1, ".sforge", "req.md"), "second");

        Assert.True(await Seen(), "no event after req.md was rewritten");
    }

    [Fact]
    [Trait("AC", "workspaces.file-watch")]
    public async Task NewWorkspaceFolder_IsSeen()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wt", "w2"));

        Assert.True(await Seen(), "no event after wt/w2 was created");
    }

    [Fact]
    [Trait("AC", "workspaces.file-watch")]
    public async Task ScratchAndSourceWrites_AreNotSeen()
    {
        File.WriteAllText(Path.Combine(_w1, ".sforge", "scratch", "probe.txt"), "x");
        File.WriteAllText(Path.Combine(_w1, ".sforge", "scratch", "probe.json"), "{}");
        File.WriteAllText(Path.Combine(_w1, "src", "Program.cs"), "class P {}");

        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Equal(0, Volatile.Read(ref _events));
    }

    private async Task<bool> Seen()
    {
        var until = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < until)
        {
            if (Volatile.Read(ref _events) > 0)
            {
                return true;
            }

            await Task.Delay(20);
        }

        return false;
    }
}
