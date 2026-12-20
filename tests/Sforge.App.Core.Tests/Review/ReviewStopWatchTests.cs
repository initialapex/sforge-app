using System.Collections.Concurrent;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>
/// The lead's review-stop.json is seen like req.md (review-state-source: the app watches it), so the workspace's
/// details are read again and the detail page shows the stop.
/// </summary>
public sealed class ReviewStopWatchTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(2);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-watch-stops-" + Guid.NewGuid().ToString("N"));
    private readonly string _w1;
    private readonly RepositoryWatcher _watcher = new();
    private readonly ConcurrentQueue<WorkspaceFileEventArgs> _events = new();

    public ReviewStopWatchTests()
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
    [Trait("AC", "mockup-review.waiting")]
    public async Task StopsFileWritten_IsSeenAsReq_OfThatWorkspace()
    {
        File.WriteAllText(Path.Combine(_w1, ".sforge", ReviewPaths.StopsFileName), """{ "stops": [] }""");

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
