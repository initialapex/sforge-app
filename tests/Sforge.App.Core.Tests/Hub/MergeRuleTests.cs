using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>
/// The merge rule against real git (merge-source decision, as probe.ps1 showed it): a temporary repository with a bare
/// remote, workspaces m (pr, merged into develop on the remote by another clone), u (pr, a commit not merged) and
/// s (spec, no commit of its own).
/// </summary>
public sealed class MergeRuleTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 11, 12, 0, 0, TimeSpan.FromHours(8));

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-merge-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _remote;
    private readonly string _repo;
    private readonly ProcessRunner _git = new();

    public MergeRuleTests()
    {
        _remote = Path.Combine(_root, "remote.git");
        _repo = Path.Combine(_root, "repo");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            {
                // git writes its objects read-only.
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temporary folder left behind does not fail the test.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above.
        }
    }

    private static WorkspaceInfo Ws(string id, string phase, string branch) =>
        new(id, "Title " + id, "feat", phase, branch, @"C:\unused\" + id, AgentActivity.Idle, null);

    private async Task GitAsync(string folder, params string[] arguments)
    {
        string[] identity = ["-c", "user.email=test@example.invalid", "-c", "user.name=test", "-c", "commit.gpgsign=false"];
        var result = await _git.RunAsync(new ProcessRequest("git", [.. identity, .. arguments], folder, TimeSpan.FromSeconds(60)));
        Assert.True(result.Started && result.ExitCode == 0, $"git {string.Join(' ', arguments)} failed: {result.StdErr}");
    }

    private async Task CommitFileAsync(string folder, string file)
    {
        await File.WriteAllTextAsync(Path.Combine(folder, file), file);
        await GitAsync(folder, "add", file);
        await GitAsync(folder, "commit", "-q", "-m", "add " + file);
    }

    // The fixture of probe.ps1: m is merged on the remote only, so the local develop does not have it.
    private async Task CreateFixtureAsync()
    {
        await GitAsync(_root, "init", "-q", "--bare", "-b", "develop", _remote);
        await GitAsync(_root, "init", "-q", "-b", "develop", _repo);
        await File.WriteAllTextAsync(Path.Combine(_repo, ".sforge.json"), """{ "version": 1, "baseBranch": "develop", "remote": "origin" }""");
        await GitAsync(_repo, "add", ".sforge.json");
        await GitAsync(_repo, "commit", "-q", "-m", "init");
        await GitAsync(_repo, "remote", "add", "origin", _remote);
        await GitAsync(_repo, "push", "-q", "origin", "develop");

        await GitAsync(_repo, "checkout", "-q", "-b", "feat/m");
        await CommitFileAsync(_repo, "m.txt");
        await GitAsync(_repo, "push", "-q", "origin", "feat/m");
        await GitAsync(_repo, "checkout", "-q", "develop");

        await GitAsync(_repo, "checkout", "-q", "-b", "feat/u");
        await CommitFileAsync(_repo, "u.txt");
        await GitAsync(_repo, "checkout", "-q", "develop");

        await GitAsync(_repo, "branch", "feat/s");

        var other = Path.Combine(_root, "other");
        await GitAsync(_root, "clone", "-q", _remote, other);
        await GitAsync(other, "merge", "-q", "--no-ff", "origin/feat/m", "-m", "Merge feat/m");
        await GitAsync(other, "push", "-q", "origin", "develop");
    }

    private ForgeHub ListedHub()
    {
        var hub = new ForgeHub(null);
        hub.Apply(new RepositoryOpened(_repo, T0));
        hub.Apply(new WorkspacesListed([Ws("m", "pr", "feat/m"), Ws("u", "pr", "feat/u"), Ws("s", "spec", "feat/s")], T0));
        return hub;
    }

    [Fact]
    [Trait("AC", "inbox.merge-rule")]
    public async Task Check_FetchesTheBase_AndListsOnlyTheMergedPrWorkspace()
    {
        await CreateFixtureAsync();
        var hub = ListedHub();
        var runner = new RecordingProcessRunner(_git);
        using var source = new MergeSource(hub, runner, TimeProvider.System);

        await source.OpenAsync(_repo);
        await source.CheckAsync();

        var fetch = runner.Requests.First(r => r.Arguments.Contains("fetch"));
        Assert.Equal("git", Path.GetFileNameWithoutExtension(fetch.FileName));
        Assert.Equal(_repo, fetch.WorkingDirectory);
        Assert.Equal(["fetch", "origin", "develop"], fetch.Arguments.Where(a => !a.StartsWith('-')));
        Assert.Equal("0", fetch.Environment?["GIT_TERMINAL_PROMPT"]);
        Assert.Equal(TimeSpan.FromSeconds(60), fetch.Timeout);
        Assert.Equal(["m"], hub.State.Merged);
        Assert.Null(hub.State.MergeError);
    }

    [Fact]
    [Trait("AC", "inbox.merge-rule")]
    public async Task RemoteGone_ReportsGitsMessage_AndStillChecksTheLocalRefs()
    {
        await CreateFixtureAsync();

        // A first check fetched origin/develop, which has m's merge.
        using (var first = new MergeSource(ListedHub(), _git, TimeProvider.System))
        {
            await first.OpenAsync(_repo);
            await first.CheckAsync();
        }

        foreach (var file in Directory.EnumerateFiles(_remote, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_remote, recursive: true);
        var hub = ListedHub();
        using var source = new MergeSource(hub, _git, TimeProvider.System);

        await source.OpenAsync(_repo);
        await source.CheckAsync();

        Assert.False(string.IsNullOrWhiteSpace(hub.State.MergeError));
        Assert.Contains("remote.git", hub.State.MergeError, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["m"], hub.State.Merged);
    }
}
