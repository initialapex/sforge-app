using System.Collections.Concurrent;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>
/// The agent's review-replies.md is seen like req.md, so the workspace's details are read again and the 規格 tab
/// shows the replies (reply-channel decision).
/// </summary>
public sealed class RepliesWatchTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(2);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-watch-replies-" + Guid.NewGuid().ToString("N"));
    private readonly string _w1;
    private readonly RepositoryWatcher _watcher = new();
    private readonly ConcurrentQueue<WorkspaceFileEventArgs> _events = new();

    public RepliesWatchTests()
    {
        _w1 = Path.Combine(_root, "wt", "w1");
        Directory.CreateDirectory(Path.Combine(_w1, ".sforge"));
        File.WriteAllText(Path.Combine(_w1, ".sforge", "req.md"), "first");
        File.WriteAllText(Path.Combine(_root, ".sforge.json"), """{ "version": 1, "worktreeRoot": "wt" }""");
        _watcher.Changed += (_, e) =>
        {
            if (e is WorkspaceFileEventArgs file)
            {
                _events.Enqueue(file);
            }
        };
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
    [Trait("AC", "spec-review.replies")]
    public async Task RepliesFileWritten_IsSeenAsReq_OfThatWorkspace()
    {
        File.WriteAllText(Path.Combine(_w1, ".sforge", ReviewPaths.RepliesFileName), "## c1\nDone.\n");

        var deadline = DateTime.UtcNow + Wait;
        while (_events.IsEmpty && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        var seen = Assert.Single(_events.DistinctBy(e => (e.WorkspacePath, e.File)));
        Assert.Equal(_w1, seen.WorkspacePath);
        Assert.Equal(WorkspaceFile.Req, seen.File);
    }
}
