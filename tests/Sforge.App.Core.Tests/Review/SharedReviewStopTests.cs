using System.Collections.Concurrent;
using System.Text.Json;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>The review stops and answers of a workspace are in the shared state (stop-data-flow, answers-watch decisions).</summary>
public sealed class SharedReviewStopTests : IDisposable
{
    private const string Stop = """{ "stops": [ { "id": "spec-final", "kind": "spec-final", "round": 1, "requestedAt": "2026-12-22T21:00:00+08:00" } ] }""";
    private const string Answer = """{ "answers": [ { "stopId": "spec-final", "state": "approved", "round": 1, "at": "2026-12-22T21:05:00+08:00" } ] }""";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-shared-stops-" + Guid.NewGuid().ToString("N"));
    private readonly string _worktree;
    private readonly ForgeHub _hub = new(null);
    private readonly RepositoryWatcher _watcher = new();
    private readonly WorkspaceDetailSource _details;
    private readonly WorkspaceSource _source;

    public SharedReviewStopTests()
    {
        _worktree = Path.Combine(_root, "wt", "w1");
        Directory.CreateDirectory(Path.Combine(_worktree, ".sforge"));
        File.WriteAllText(Path.Combine(_root, ".sforge.json"), """{ "version": 1, "worktreeRoot": "wt" }""");
        var runner = new Cli(_worktree);
        _details = new WorkspaceDetailSource(_hub, runner, _watcher, TimeProvider.System);
        _source = new WorkspaceSource(_hub, runner, _watcher, TimeProvider.System, _details);
    }

    private WorkspaceDetail? Detail => _hub.State.Details.GetValueOrDefault("w1");

    public void Dispose()
    {
        _source.Dispose();
        _details.Dispose();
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
    [Trait("AC", "review-stop.shared-state")]
    public async Task TheDetails_HoldTheStopsAndTheAnswers()
    {
        Write(ReviewPaths.StopsFileName, Stop);
        Write(ReviewPaths.StopAnswersFileName, Answer);

        await OpenAsync();

        Assert.Equal([("spec-final", ReviewStopKind.SpecFinal)], Detail!.Stops.Select(s => (s.Id, s.Kind)));
        Assert.Equal([("spec-final", ReviewStopAnswerState.Approved)], Detail.StopAnswers.Select(a => (a.StopId, a.State)));
    }

    [Fact]
    [Trait("AC", "review-stop.shared-state")]
    public async Task ABrokenStopsFile_IsNoStop_AndTheDetailsAreStillRead()
    {
        Write(ReviewPaths.StopsFileName, Stop);
        await OpenAsync();
        Assert.Single(Detail!.Stops);

        Write(ReviewPaths.StopsFileName, "{ not json");
        await _details.RefreshDetailAsync("w1");

        Assert.Empty(Detail!.Stops);
        Assert.Equal("goal", Detail.Req!.Goal);
        Assert.Null(Detail.Error);
    }

    [Fact]
    [Trait("AC", "review-stop.shared-state")]
    public async Task AStopWrittenLater_AndItsAnswer_ReachTheSharedState()
    {
        await OpenAsync();
        Assert.Empty(Detail!.Stops);

        Write(ReviewPaths.StopsFileName, Stop);
        await WaitUntil(() => Detail!.Stops.Count == 1);

        Write(ReviewPaths.StopAnswersFileName, Answer);
        await WaitUntil(() => Detail!.StopAnswers.Count == 1);
    }

    [Fact]
    [Trait("AC", "review-stop.shared-state")]
    public async Task TheAnswersFile_IsSeenAsReq()
    {
        var events = new ConcurrentQueue<WorkspaceFileEventArgs>();
        _watcher.Changed += (_, e) =>
        {
            if (e is WorkspaceFileEventArgs file)
            {
                events.Enqueue(file);
            }
        };
        _watcher.Watch(_root, [_worktree]);

        Write(ReviewPaths.StopAnswersFileName, Answer);

        await WaitUntil(() => !events.IsEmpty);
        Assert.All(events, e => Assert.Equal((_worktree, WorkspaceFile.Req), (e.WorkspacePath, e.File)));
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private void Write(string name, string text) => File.WriteAllText(Path.Combine(_worktree, ".sforge", name), text);

    private async Task OpenAsync()
    {
        await _source.OpenAsync(_root, @"C:\t\sforge.exe");
        await WaitUntil(() => Detail?.Req is not null);
    }

    // sforge list, req show and verify list of one idle workspace in phase spec.
    private sealed class Cli(string worktree) : IProcessRunner
    {
        public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
        {
            object data = request.Arguments[0] switch
            {
                "list" => new
                {
                    workshops = new[]
                    {
                        new { id = "w1", title = "W1", type = "fix", phase = "spec", branch = "fix/w1", path = worktree, state = "idle", stateUpdatedAt = (string?)null },
                    },
                },
                "req" => RequestData,
                _ => new { head = "h", cases = Array.Empty<object>(), summary = new { total = 0, ok = 0, pass = 0, fail = 0, stale = 0, missing = 0 } },
            };
            return Task.FromResult(new ProcessResult(true, 0, JsonSerializer.Serialize(new { exitCode = 0, message = "ok", data }), string.Empty, false));
        }

        private static object RequestData => new
        {
            path = "req.md",
            frontmatter = new Dictionary<string, string>(),
            goal = "goal",
            decisions = Array.Empty<object>(),
            acceptance = Array.Empty<object>(),
            open = Array.Empty<object>(),
            progress = new { steps = Array.Empty<object>(), next = (string?)null, closed = 0, total = 0 },
        };
    }
}
