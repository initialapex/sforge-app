using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>When the details of a workspace are read (detail-refresh, detail-debounce decisions).</summary>
public sealed class WorkspaceDetailSourceTests : IDisposable
{
    private const string Exe = @"C:\t\sforge.exe";
    private const string Repo = @"C:\work\repo";
    private static readonly string[] ReqShow = ["req", "show", "--json"];
    private static readonly string[] VerifyList = ["verify", "list", "--json"];

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.FromHours(8)));
    private readonly ForgeHub _hub = new(null);
    private readonly FakeWatcher _watcher = new();
    private readonly CliRunner _runner = new();
    private readonly WorkspaceDetailSource _details;
    private readonly WorkspaceSource _source;

    public WorkspaceDetailSourceTests()
    {
        _details = new WorkspaceDetailSource(_hub, _runner, _watcher, _time);
        _source = new WorkspaceSource(_hub, _runner, _watcher, _time, _details);
    }

    public void Dispose()
    {
        _source.Dispose();
        _details.Dispose();
    }

    private static string PathOf(string id) => Repo + @"\.claude\worktrees\" + id;

    [Fact]
    [Trait("AC", "details.read-triggers")]
    public async Task Open_ReadsEveryWorkspace_InItsOwnWorktree()
    {
        _runner.List(("a", "spec", "idle"), ("b", "implement", "running"));

        await _source.OpenAsync(Repo, Exe);
        await WaitUntil(() => HasBoth("a") && HasBoth("b"));

        foreach (var id in new[] { "a", "b" })
        {
            Assert.Equal(1, _runner.Count(ReqShow, id));
            Assert.Equal(1, _runner.Count(VerifyList, id));
            var detail = _hub.State.Details[id];
            Assert.Equal("goal of " + PathOf(id), detail.Req!.Goal);
            Assert.Equal(_runner.LastHead(id), detail.Verify!.Head);
            Assert.Null(detail.Error);
        }

        Assert.All(_runner.DetailRequests, r => Assert.Equal(Exe, r.FileName));
    }

    [Fact]
    public async Task ARead_BringsTheRunCommand_OfTheMainCheckout()
    {
        using var main = new TempFolder();
        main.Write(".sforge.json", """{ "runCommand": "tools\\run.cmd" }""");
        _runner.List(("a", "verify", "idle"));

        await _source.OpenAsync(main.Path, Exe);
        await WaitUntil(() => HasBoth("a"));

        Assert.Equal(@"tools\run.cmd", _hub.State.Details["a"].RunCommand);
    }

    [Fact]
    [Trait("AC", "details.read-triggers")]
    public async Task NextListWithTheSameRows_RunsOnlyVerifyList_ForVerifyIntegrateAndPr()
    {
        _runner.List(("a", "spec", "idle"), ("b", "verify", "idle"), ("c", "integrate", "idle"), ("d", "pr", "idle"), ("e", "implement", "running"));
        await _source.OpenAsync(Repo, Exe);
        await WaitUntil(() => new[] { "a", "b", "c", "d", "e" }.All(HasBoth));
        _runner.ClearRequests();

        await _source.RefreshAsync();
        await WaitUntil(() => new[] { "b", "c", "d" }.All(id => _runner.Count(VerifyList, id) == 1));
        await Settle();

        Assert.Equal(0, _runner.Count(ReqShow));
        Assert.Equal(3, _runner.Count(VerifyList));
        Assert.Equal(_runner.LastHead("d"), _hub.State.Details["d"].Verify!.Head);
    }

    [Fact]
    [Trait("AC", "details.read-triggers")]
    public async Task AChangedOrNewRow_ReadsThatWorkspaceOnly()
    {
        _runner.List(("a", "spec", "idle"), ("b", "spec", "idle"));
        await _source.OpenAsync(Repo, Exe);
        await WaitUntil(() => HasBoth("a") && HasBoth("b"));
        _runner.ClearRequests();

        _runner.List(("a", "target", "idle"), ("b", "spec", "idle"), ("c", "spec", "idle"));
        await _source.RefreshAsync();
        await WaitUntil(() => _runner.Count(VerifyList, "a") == 1 && HasBoth("c"));
        await Settle();

        Assert.Equal(1, _runner.Count(ReqShow, "a"));
        Assert.Equal(1, _runner.Count(ReqShow, "c"));
        Assert.Equal(1, _runner.Count(VerifyList, "c"));
        Assert.Equal(0, _runner.Count(ReqShow, "b") + _runner.Count(VerifyList, "b"));

        _runner.ClearRequests();
        _runner.List(("a", "target", "waiting"), ("b", "spec", "idle"), ("c", "spec", "idle"));
        await _source.RefreshAsync();
        await WaitUntil(() => _runner.Count(VerifyList, "a") == 1);
        await Settle();

        Assert.Equal(1, _runner.Count(ReqShow, "a"));
        Assert.Equal(2, _runner.DetailRequests.Count);
    }

    [Fact]
    [Trait("AC", "details.read-triggers")]
    public async Task ReqFileEventBurst_ReadsThatWorkspaceOnce_300msAfterTheLastEvent()
    {
        _runner.List(("a", "spec", "idle"), ("b", "spec", "idle"));
        await _source.OpenAsync(Repo, Exe);
        await WaitUntil(() => HasBoth("a") && HasBoth("b"));
        _runner.ClearRequests();

        for (var i = 0; i < 5; i++)
        {
            _watcher.Raise(PathOf("a"), WorkspaceFile.Req);
            _time.Advance(TimeSpan.FromMilliseconds(20));
        }

        _time.Advance(TimeSpan.FromMilliseconds(279));
        await Settle();
        Assert.Empty(_runner.DetailRequests);

        _time.Advance(TimeSpan.FromMilliseconds(2));
        await WaitUntil(() => _runner.Count(VerifyList, "a") == 1);
        await Settle();

        Assert.Equal(1, _runner.Count(ReqShow, "a"));
        Assert.Equal(2, _runner.DetailRequests.Count);
        Assert.Equal(_runner.LastHead("a"), _hub.State.Details["a"].Verify!.Head);
    }

    [Fact]
    [Trait("AC", "details.read-triggers")]
    public async Task VerifyJsonEvent_RunsOnlyVerifyList_AndNoList()
    {
        _runner.List(("a", "spec", "idle"), ("b", "spec", "idle"));
        await _source.OpenAsync(Repo, Exe);
        await WaitUntil(() => HasBoth("a") && HasBoth("b"));
        _runner.ClearRequests();

        _watcher.Raise(PathOf("a"), WorkspaceFile.Verify);
        _time.Advance(TimeSpan.FromMilliseconds(301));
        await WaitUntil(() => _runner.Count(VerifyList, "a") == 1);
        await Settle();

        Assert.Equal(0, _runner.Count(ReqShow));
        Assert.Equal(1, _runner.Count(VerifyList));
        Assert.Equal(0, _runner.ListCount);
        Assert.Equal(_runner.LastHead("a"), _hub.State.Details["a"].Verify!.Head);
    }

    [Fact]
    [Trait("AC", "details.read-triggers")]
    public async Task RefreshDetail_ReadsBoth_AndCompletesWhenTheHubHoldsTheResult()
    {
        _runner.List(("a", "spec", "idle"), ("b", "spec", "idle"));
        await _source.OpenAsync(Repo, Exe);
        await WaitUntil(() => HasBoth("a") && HasBoth("b"));
        _runner.ClearRequests();

        await _details.RefreshDetailAsync("a");

        Assert.Equal(1, _runner.Count(ReqShow, "a"));
        Assert.Equal(1, _runner.Count(VerifyList, "a"));
        Assert.Equal(2, _runner.DetailRequests.Count);
        Assert.Equal(_runner.LastHead("a"), _hub.State.Details["a"].Verify!.Head);
    }

    [Fact]
    [Trait("AC", "details.read-triggers")]
    public async Task Every60Seconds_NoWorkspaceOutsideTheLatePhasesIsReadAgain()
    {
        _runner.List(("a", "spec", "idle"), ("b", "implement", "running"), ("c", "pr", "idle"));
        await _source.OpenAsync(Repo, Exe);
        await WaitUntil(() => HasBoth("a") && HasBoth("b") && HasBoth("c"));
        _runner.ClearRequests();

        _time.Advance(TimeSpan.FromSeconds(60));
        await WaitUntil(() => _runner.ListCount == 1 && _runner.Count(VerifyList, "c") == 1);
        await Settle();

        Assert.Equal(0, _runner.Count(ReqShow));
        Assert.Equal(1, _runner.Count(VerifyList));
    }

    [Fact]
    [Trait("AC", "details.read-triggers")]
    public async Task ACommandThatFails_TellsTheHubForThatWorkspace()
    {
        _runner.List(("a", "spec", "idle"), ("b", "spec", "idle"));
        _runner.Answer = r => r.WorkingDirectory == PathOf("a") && r.Arguments[0] == "req"
            ? FakeProcessRunner.Exited(1, """{ "exitCode": 1, "message": "boom", "data": null }""")
            : null;

        await _source.OpenAsync(Repo, Exe);
        await WaitUntil(() => _hub.State.Details.ContainsKey("a") && HasBoth("b"));

        Assert.Equal("boom", _hub.State.Details["a"].Error);
        Assert.Null(_hub.State.Details["b"].Error);
    }

    [Fact]
    [Trait("AC", "details.read-triggers")]
    public async Task AnExeThatDoesNotStart_TellsTheHub()
    {
        _runner.List(("a", "spec", "idle"));
        _runner.Answer = r => r.Arguments[0] == "verify" ? ProcessResult.NotStarted : null;

        await _source.OpenAsync(Repo, Exe);
        await WaitUntil(() => _hub.State.Details.ContainsKey("a"));

        Assert.Contains(Exe, _hub.State.Details["a"].Error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "details.concurrency")]
    public async Task SixNewWorkspaces_NeverMoreThanFourProcessesAtOnce()
    {
        string[] ids = ["a", "b", "c", "d", "e", "f"];
        _runner.List([.. ids.Select(id => (id, "spec", "idle"))]);
        _runner.Hold();

        await _source.OpenAsync(Repo, Exe);
        await WaitUntil(() => _runner.Running == 4);
        await Settle();
        Assert.Equal(4, _runner.Running);

        _runner.Release();
        await WaitUntil(() => ids.All(HasBoth));

        Assert.Equal(4, _runner.MaxRunning);
        Assert.All(ids, id => Assert.Equal(1, _runner.Count(ReqShow, id)));
    }

    [Fact]
    [Trait("AC", "details.concurrency")]
    public async Task TriggersDuringARead_StartNoSecondProcess_AndQueueExactlyOneMoreRead()
    {
        _runner.List(("a", "spec", "idle"));
        await _source.OpenAsync(Repo, Exe);
        await WaitUntil(() => HasBoth("a"));
        _runner.ClearRequests();
        _runner.Hold();

        var first = _details.RefreshDetailAsync("a");
        await WaitUntil(() => _runner.Running == 1);
        var second = _details.RefreshDetailAsync("a");
        _watcher.Raise(PathOf("a"), WorkspaceFile.Req);
        _time.Advance(TimeSpan.FromMilliseconds(301));
        _runner.List(("a", "spec", "running"));
        await _source.RefreshAsync();
        var third = _details.RefreshDetailAsync("a");
        await Settle();

        Assert.Equal(1, _runner.Running);
        Assert.Single(_runner.DetailRequests);

        _runner.Release();
        await Task.WhenAll(first, second, third);
        await Settle();

        Assert.Equal(2, _runner.Count(ReqShow, "a"));
        Assert.Equal(2, _runner.Count(VerifyList, "a"));
        Assert.Equal(1, _runner.MaxRunning);
        Assert.Equal(_runner.LastHead("a"), _hub.State.Details["a"].Verify!.Head);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    // Lets work that a trigger may have started reach the runner before a test asserts that none did.
    private static Task Settle() => Task.Delay(150);

    private bool HasBoth(string id) =>
        _hub.State.Details.TryGetValue(id, out var d) && d.Req is not null && d.Verify is not null && d.Error is null;

    /// <summary>A watcher that a test drives; events carry the workspace and the file like the real one.</summary>
    private sealed class FakeWatcher : IRepositoryWatcher
    {
        public event EventHandler? Changed;

        public void Watch(string repository, IReadOnlyList<string> workspacePaths)
        {
        }

        public void Raise(string workspacePath, WorkspaceFile file) =>
            Changed?.Invoke(this, new WorkspaceFileEventArgs(workspacePath, file));

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Answers <c>list</c> with <see cref="List"/>'s workshops and <c>req show</c>/<c>verify list</c> with views that
    /// name the worktree (each verify list gets a new head); <see cref="Hold"/> keeps detail runs open.
    /// </summary>
    private sealed class CliRunner : IProcessRunner
    {
        private readonly object _lock = new();
        private readonly List<ProcessRequest> _requests = [];
        private readonly Dictionary<string, string> _heads = new(StringComparer.OrdinalIgnoreCase);
        private TaskCompletionSource _gate = Opened();
        private string _listJson = string.Empty;
        private int _running;
        private int _issued;

        /// <summary>An answer that replaces the default for a detail run; null keeps the default.</summary>
        public Func<ProcessRequest, ProcessResult?>? Answer { get; set; }

        public int Running => Volatile.Read(ref _running);

        public int MaxRunning { get; private set; }

        public int ListCount
        {
            get
            {
                lock (_lock)
                {
                    return _requests.Count(r => r.Arguments[0] == "list");
                }
            }
        }

        public List<ProcessRequest> DetailRequests
        {
            get
            {
                lock (_lock)
                {
                    return [.. _requests.Where(r => r.Arguments[0] != "list")];
                }
            }
        }

        public void List(params (string Id, string Phase, string State)[] workshops)
        {
            var data = new
            {
                exitCode = 0,
                message = "...",
                data = new
                {
                    workshops = workshops.Select(w => new
                    {
                        id = w.Id,
                        title = "Title " + w.Id,
                        type = "feat",
                        phase = w.Phase,
                        branch = "feat/" + w.Id,
                        path = PathOf(w.Id),
                        state = w.State,
                        stateUpdatedAt = (string?)null,
                    }),
                },
            };
            Volatile.Write(ref _listJson, JsonSerializer.Serialize(data));
        }

        public int Count(string[] arguments, string? id = null)
        {
            lock (_lock)
            {
                return _requests.Count(r => r.Arguments.SequenceEqual(arguments)
                    && (id is null || string.Equals(r.WorkingDirectory, PathOf(id), StringComparison.OrdinalIgnoreCase)));
            }
        }

        public string? LastHead(string id)
        {
            lock (_lock)
            {
                return _heads.GetValueOrDefault(PathOf(id));
            }
        }

        public void ClearRequests()
        {
            lock (_lock)
            {
                _requests.Clear();
                MaxRunning = _running;
            }
        }

        public void Hold() => _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _gate.TrySetResult();

        public async Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
        {
            if (request.Arguments.Count > 0 && request.Arguments[0] == "list")
            {
                lock (_lock)
                {
                    _requests.Add(request);
                }

                return FakeProcessRunner.Exited(0, Volatile.Read(ref _listJson));
            }

            lock (_lock)
            {
                _requests.Add(request);
                _running++;
                MaxRunning = Math.Max(MaxRunning, _running);
            }

            try
            {
                await _gate.Task.ConfigureAwait(false);
                return Answer?.Invoke(request) ?? Default(request);
            }
            finally
            {
                lock (_lock)
                {
                    _running--;
                }
            }
        }

        private static TaskCompletionSource Opened()
        {
            var open = new TaskCompletionSource();
            open.SetResult();
            return open;
        }

        private ProcessResult Default(ProcessRequest request)
        {
            var worktree = request.WorkingDirectory ?? string.Empty;
            object data;
            if (request.Arguments[0] == "req")
            {
                data = new
                {
                    path = worktree + @"\.sforge\req.md",
                    frontmatter = new Dictionary<string, string> { ["id"] = Path.GetFileName(worktree) },
                    goal = "goal of " + worktree,
                    decisions = Array.Empty<object>(),
                    acceptance = Array.Empty<object>(),
                    open = Array.Empty<object>(),
                    progress = new { steps = Array.Empty<object>(), next = (string?)null, closed = 0, total = 0 },
                };
            }
            else
            {
                string head;
                lock (_lock)
                {
                    head = "head-" + ++_issued;
                    _heads[worktree] = head;
                }

                data = new
                {
                    head,
                    cases = Array.Empty<object>(),
                    summary = new { total = 0, ok = 0, unverified = 0, failed = 0, outdated = 0, needsDeveloper = 0 },
                };
            }

            return FakeProcessRunner.Exited(0, JsonSerializer.Serialize(new { exitCode = 0, message = "ok", data }));
        }
    }
}
