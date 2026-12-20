using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>Copies of unusual repositories, and two runs of the app on one data folder, with real git.</summary>
public sealed class ReferenceCopiesLimitsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-refl-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _dev;
    private readonly CloneRunner _runner = new();
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly ReferenceCopies _copies;

    public ReferenceCopiesLimitsTests()
    {
        _dev = Directory.CreateDirectory(Path.Combine(_root, "dev")).FullName;
        Git("init", "-q", "-b", "work");
        _copies = Copies();
    }

    public void Dispose()
    {
        // git writes its objects read-only.
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private ReferenceCopies Copies() => new(Path.Combine(_root, "data"), _runner, _time);

    private void Git(params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = _dev, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in (string[])["-c", "user.name=t", "-c", "user.email=t@t", "-c", "core.autocrlf=false", .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {error}");
    }

    private void Commit(string text)
    {
        File.WriteAllText(Path.Combine(_dev, "a.txt"), text);
        Git("add", ".");
        Git("commit", "-q", "-m", text);
    }

    private static string Read(ReferenceCopy? copy) => File.ReadAllText(Path.Combine(copy!.Path, "a.txt"));

    [Fact]
    public async Task ADetachedCheckoutWithoutABaseBranch_GivesItsCommit_AndIsClonedOnce()
    {
        Commit("one");
        Git("checkout", "-q", "--detach");
        Git("branch", "-q", "-D", "work");

        var first = await _copies.PrepareAsync(_dev);
        Assert.Equal(("one", "checkout HEAD"), (Read(first), first!.Ref));

        Commit("two");
        Assert.Equal("two", Read(await _copies.PrepareAsync(_dev)));
        Assert.Single(_runner.Clones);
    }

    [Fact]
    public async Task ARepositoryWithoutCommits_IsNotClonedAtEveryStart()
    {
        Assert.Null(await _copies.PrepareAsync(_dev));
        Assert.Null(await _copies.PrepareAsync(_dev));
        Assert.Single(_runner.Clones);

        Commit("one");
        _time.Advance(ReferenceCopies.RetryAfter + TimeSpan.FromSeconds(1));
        Assert.Equal("one", Read(await _copies.PrepareAsync(_dev)));
    }

    [Fact]
    public async Task AnotherRunOfTheApp_LeavesAnUnfinishedCloneAlone()
    {
        Commit("one");
        _runner.Cloned = new TaskCompletionSource();
        _runner.Hold = new TaskCompletionSource();
        var making = _copies.PrepareAsync(_dev);
        await _runner.Cloned.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var unfinished = Assert.Single(_runner.Clones);

        Copies().Prune([]);

        Assert.True(Directory.Exists(unfinished));
        Assert.Contains("." + Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + ".", Path.GetFileName(unfinished), StringComparison.Ordinal);
        _runner.Hold.SetResult();
        Assert.Equal("one", Read(await making));
        Assert.False(Directory.Exists(unfinished));
    }

    [Fact]
    public void Prune_DeletesWhatAKilledRunLeftBehind_OnceItIsOld()
    {
        var left = Directory.CreateDirectory(Path.Combine(_copies.Folder, "dev-12345678.4242.new")).FullName;
        _copies.Prune([_dev]);
        Assert.True(Directory.Exists(left));

        Directory.SetLastWriteTimeUtc(left, _time.GetUtcNow().UtcDateTime - TimeSpan.FromHours(25));
        _copies.Prune([_dev]);
        Assert.False(Directory.Exists(left));
    }

    // Real git; it notes where each clone is made and can stop after one.
    private sealed class CloneRunner : IProcessRunner
    {
        private readonly ProcessRunner _git = new();

        public List<string> Clones { get; } = [];

        public TaskCompletionSource? Cloned { get; set; }

        public TaskCompletionSource? Hold { get; set; }

        public async Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
        {
            var result = await _git.RunAsync(request, cancellationToken);
            if (request.Arguments.Contains("clone"))
            {
                Clones.Add(request.Arguments[^1]);
                Cloned?.TrySetResult();
                await (Hold?.Task ?? Task.CompletedTask);
            }

            return result;
        }
    }
}
