using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>When the merge source checks (close-section decision): on a list with a pr workspace, every 5 minutes, on activation.</summary>
public sealed class MergeSourceTests : IDisposable
{
    private readonly FakeTimeProvider _time = new(Now);
    private readonly ForgeHub _hub = new(null);
    private readonly GatedGitRunner _git = new();
    private readonly MergeSource _source;

    public MergeSourceTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _source = new MergeSource(_hub, _git, _time);
    }

    public void Dispose() => _source.Dispose();

    private void List(params WorkspaceInfo[] workspaces) => _hub.Apply(new WorkspacesListed(workspaces, _time.GetUtcNow()));

    [Fact]
    [Trait("AC", "inbox.merge-triggers")]
    public async Task NoWorkspaceInPhasePr_NoCheckOnOpen_NorAfterFiveMinutes()
    {
        await _source.OpenAsync(Repo);
        List(Ws("w2", "implement"), Ws("w3", "verify"));

        _time.Advance(TimeSpan.FromMinutes(5));
        await Task.Delay(200);

        Assert.Equal(0, _git.Fetches);
    }

    [Fact]
    [Trait("AC", "inbox.merge-triggers")]
    public async Task AListWithAPrWorkspace_ChecksOnce()
    {
        await _source.OpenAsync(Repo);

        List(Ws("w1", "pr"));

        await WaitUntil(() => _git.Fetches == 1 && _git.Logs == 1 && _git.Running == 0);
        await Task.Delay(100);
        Assert.Equal(1, _git.Fetches);
    }

    [Fact]
    [Trait("AC", "inbox.merge-triggers")]
    public async Task WhileAWorkspaceIsInPhasePr_ChecksEveryFiveMinutes()
    {
        await _source.OpenAsync(Repo);
        List(Ws("w1", "pr"));
        await WaitUntil(() => _git.Fetches == 1 && _git.Logs == 1 && _git.Running == 0);

        _time.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1));
        await Task.Delay(100);
        Assert.Equal(1, _git.Fetches);
        _time.Advance(TimeSpan.FromSeconds(1));

        await WaitUntil(() => _git.Fetches == 2);
    }

    [Fact]
    [Trait("AC", "inbox.merge-triggers")]
    public async Task WindowActivated_ChecksAgain()
    {
        await _source.OpenAsync(Repo);
        List(Ws("w1", "pr"));
        await WaitUntil(() => _git.Fetches == 1 && _git.Logs == 1 && _git.Running == 0);

        await _source.CheckAsync();

        Assert.Equal(2, _git.Fetches);
    }

    [Fact]
    [Trait("AC", "inbox.merge-triggers")]
    public async Task TriggersDuringACheck_RunExactlyOneMore_NeverTwoAtOnce()
    {
        await _source.OpenAsync(Repo);
        List(Ws("w1", "pr"));
        await WaitUntil(() => _git.Fetches == 1 && _git.Logs == 1 && _git.Running == 0);
        _git.Hold();

        var first = _source.CheckAsync();
        await WaitUntil(() => _git.Running == 1);
        var second = _source.CheckAsync();
        _time.Advance(TimeSpan.FromMinutes(5));
        var third = _source.CheckAsync();
        _git.Release();
        await Task.WhenAll(first, second, third).WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(100);

        Assert.Equal(3, _git.Fetches);
        Assert.Equal(1, _git.MaxRunning);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}
