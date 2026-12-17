using System.Collections.Concurrent;
using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The real watcher names the workspace and the file of each event (watcher-workspace-events decision).</summary>
public sealed class RepositoryWatcherDetailTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(2);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-watch-detail-" + Guid.NewGuid().ToString("N"));
    private readonly string _w1;
    private readonly string _w2;
    private readonly RepositoryWatcher _watcher = new();
    private readonly ConcurrentQueue<EventArgs> _events = new();

    public RepositoryWatcherDetailTests()
    {
        _w1 = Path.Combine(_root, "wt", "w1");
        _w2 = Path.Combine(_root, "wt", "w2");
        foreach (var workspace in new[] { _w1, _w2 })
        {
            Directory.CreateDirectory(Path.Combine(workspace, ".sforge", "sessions"));
            Directory.CreateDirectory(Path.Combine(workspace, ".sforge", "scratch"));
            Directory.CreateDirectory(Path.Combine(workspace, "src"));
            File.WriteAllText(Path.Combine(workspace, ".sforge", "req.md"), "first");
        }

        File.WriteAllText(Path.Combine(_root, ".sforge.json"), """{ "version": 1, "worktreeRoot": "wt" }""");
        _watcher.Changed += (_, e) => _events.Enqueue(e);
        _watcher.Watch(_root, [_w1, _w2]);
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
    [Trait("AC", "workspaces.file-watch-verify")]
    public async Task VerifyJsonWritten_IsSeenAsVerify_OfThatWorkspace()
    {
        File.WriteAllText(Path.Combine(_w1, ".sforge", "verify.json"), """{ "version": 1, "results": [] }""");

        var seen = await Next();

        Assert.Equal(_w1, seen.WorkspacePath);
        Assert.Equal(WorkspaceFile.Verify, seen.File);
        Assert.All(Workspace(), e => Assert.Equal(_w1, e.WorkspacePath));
    }

    [Fact]
    [Trait("AC", "workspaces.file-watch-verify")]
    public async Task ReqFileWritten_IsSeenAsReq_OfThatWorkspace()
    {
        File.WriteAllText(Path.Combine(_w2, ".sforge", "req.md"), "second");

        var seen = await Next();

        Assert.Equal(_w2, seen.WorkspacePath);
        Assert.Equal(WorkspaceFile.Req, seen.File);
    }

    [Fact]
    [Trait("AC", "workspaces.file-watch-verify")]
    public async Task SessionStateWrittenByRename_IsSeenAsSession()
    {
        var sessions = Path.Combine(_w1, ".sforge", "sessions");
        File.WriteAllText(Path.Combine(sessions, "s.json.tmp"), """{ "state": "running" }""");
        File.Move(Path.Combine(sessions, "s.json.tmp"), Path.Combine(sessions, "s.json"));

        var seen = await Next();

        Assert.Equal(_w1, seen.WorkspacePath);
        Assert.Equal(WorkspaceFile.Session, seen.File);
    }

    [Fact]
    [Trait("AC", "workspaces.file-watch-verify")]
    public async Task ScratchAndSourceWrites_StillRaiseNothing()
    {
        File.WriteAllText(Path.Combine(_w1, ".sforge", "scratch", "verify.json"), "{}");
        File.WriteAllText(Path.Combine(_w1, ".sforge", "scratch", "probe.txt"), "x");
        File.WriteAllText(Path.Combine(_w1, "src", "verify.json"), "{}");

        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Empty(_events);
    }

    private IEnumerable<WorkspaceFileEventArgs> Workspace() => _events.OfType<WorkspaceFileEventArgs>();

    // The first event about a workspace file; fails when none comes within the wait.
    private async Task<WorkspaceFileEventArgs> Next()
    {
        var until = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < until)
        {
            if (Workspace().FirstOrDefault() is { } seen)
            {
                return seen;
            }

            await Task.Delay(20);
        }

        Assert.Fail($"no workspace file event; events seen: {_events.Count}");
        return null!;
    }
}
