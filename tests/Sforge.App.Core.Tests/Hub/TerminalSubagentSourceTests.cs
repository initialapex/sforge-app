using System.Collections.Concurrent;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>When the terminal sessions' subagents reach the hub: after a list and every 5 seconds, only when they changed.</summary>
public sealed class TerminalSubagentSourceTests : IDisposable
{
    private const string T1 = "7e5a0000-1111-2222-3333-444455556666";

    private static readonly RunningSubagent Verifier = new("a1", "sforge:verifier", "Verify", Now);

    private readonly FakeTimeProvider _time = new(Now);
    private readonly ForgeHub _hub = new(null);
    private readonly FakeSubagents _subagents = new();
    private readonly TerminalSubagentSource _source;
    private int _reads;

    public TerminalSubagentSourceTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _source = new TerminalSubagentSource(_hub, _subagents, _time);
        _hub.Changed += (_, e) =>
        {
            if (e.Input is TerminalSubagentsRead)
            {
                Interlocked.Increment(ref _reads);
            }
        };
    }

    public void Dispose() => _source.Dispose();

    private void List() =>
        _hub.Apply(new WorkspacesListed([Ws("w1") with { Sessions = new ListedSessions([new ListedSession(T1, AgentActivity.Idle, Now)]) }], Now));

    [Fact]
    public async Task AList_ReadsTheListedSessions()
    {
        _subagents.Running[T1] = [Verifier];
        List();

        await WaitUntil(() => _hub.State.TerminalSubagents.ContainsKey(T1));
        Assert.Equal([Verifier], _hub.State.TerminalSubagents[T1]);
    }

    [Fact]
    public async Task EveryFiveSeconds_AndOnlyChangesAreApplied()
    {
        _subagents.Running[T1] = [Verifier];
        List();
        await WaitUntil(() => _reads == 1);

        _time.Advance(TerminalSubagentSource.Interval);
        await WaitUntil(() => _subagents.Reads >= 2);
        await Task.Delay(50);
        Assert.Equal(1, _reads);

        _subagents.Running[T1] = [];
        _time.Advance(TerminalSubagentSource.Interval);
        await WaitUntil(() => !_hub.State.TerminalSubagents.ContainsKey(T1));
        Assert.Equal(2, _reads);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private sealed class FakeSubagents : IClaudeSubagents
    {
        private int _reads;

        public ConcurrentDictionary<string, IReadOnlyList<RunningSubagent>> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

        public int Reads => Volatile.Read(ref _reads);

        IReadOnlyList<RunningSubagent> IClaudeSubagents.Running(string sessionId)
        {
            Interlocked.Increment(ref _reads);
            return Running.GetValueOrDefault(sessionId) ?? [];
        }
    }
}
