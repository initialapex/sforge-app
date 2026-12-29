using System.Collections.Concurrent;
using Sforge.App.Core.Instance;

namespace Sforge.App.Core.Tests.Instance;

/// <summary>A start finds the apps before 0.6.0 on its data folder, which have no pipe.</summary>
public sealed class OlderAppsTests
{
    private const int Own = 1;
    private const string Profile = @"C:\Users\dev";
    private const string DefaultData = @"C:\Users\dev\.sforge\app";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly FakeProcesses _processes = new();
    private readonly List<int> _asked = [];

    [Theory]
    [InlineData(DefaultData)]
    [InlineData(@"c:\users\DEV\.sforge\app\")]
    [InlineData(@"C:\data\one", "--data-dir", @"c:\DATA\one\", "--locale", "en")]
    [Trait("AC", "older-app.detect")]
    public async Task AnOlderAppOnTheSameFolder_IsAskedAbout(string dataRoot, params string[] arguments)
    {
        _processes.Add(10, "0.5.0", arguments);

        await ClearAsync(dataRoot, answer: false);

        Assert.Single(_asked);
    }

    [Fact]
    [Trait("AC", "older-app.detect")]
    public async Task TwoOlderApps_AreOneQuestion()
    {
        _processes.Add(10, "0.3.0");
        _processes.Add(11, "0.5.0");

        await ClearAsync(DefaultData, answer: false);

        Assert.Single(_asked);
    }

    [Theory]
    [InlineData("0.5.0", "--mcp-permission", "--pipe", "sforge-app-permission-99", "--session", "s")]
    [InlineData("0.5.0", "--data-dir", @"C:\data\other")]
    [InlineData("0.5.0", "--data-dir", "relative")]
    [InlineData("0.5.0", "--data-dir")]
    [InlineData("0.6.0")]
    [InlineData("0.10.0")]
    [InlineData(null)]
    [Trait("AC", "older-app.ignore")]
    public async Task AnotherProcess_IsNoOlderAppOfTheFolder(string? version, params string[] arguments)
    {
        _processes.Add(10, version, arguments);

        Assert.True(await ClearAsync(DefaultData, answer: false));
        AssertNothingHappened();
    }

    [Fact]
    [Trait("AC", "older-app.ignore")]
    public async Task ThisAppItself_AndAnUnreadableCommandLine_AreIgnored()
    {
        _processes.Add(Own, "0.1.0-alpha2-607-g6d99e2a");
        _processes.AddUnreadable(10, "0.5.0");

        Assert.True(await ClearAsync(DefaultData, answer: false));
        AssertNothingHappened();
    }

    [Fact]
    [Trait("AC", "older-app.ignore")]
    public async Task ARelativeFolder_IsIgnored_AlsoWhenItWouldMeanThisFolderHere()
    {
        _processes.Add(10, "0.5.0", "--data-dir", "relative");

        Assert.True(await ClearAsync(Path.GetFullPath("relative"), answer: false));
        AssertNothingHappened();
    }

    [Fact]
    [Trait("AC", "older-app.ignore")]
    public async Task AnAppThatIsJustEnding_IsNotAskedAbout()
    {
        _processes.Add(10, "0.1.0-alpha2-607-g6d99e2a");
        var clearing = ClearAsync(DefaultData, answer: false, settle: TimeSpan.FromSeconds(1));
        await Task.Delay(100);
        _processes.End(10);

        Assert.True(await clearing);
        AssertNothingHappened();
    }

    [Fact]
    [Trait("AC", "older-app.end")]
    public async Task Agreed_EndsOnlyTheOlderApps_AndWaitsForAllOfThem()
    {
        _processes.Add(10, "0.3.0");
        _processes.Add(11, "0.5.0");
        _processes.Add(12, "0.5.0", "--data-dir", @"C:\data\other");
        _processes.Add(20, "0.5.0", "--mcp-permission", "--pipe", "sforge-app-permission-11");

        var clearing = ClearAsync(DefaultData, answer: true);
        await _processes.RequestedAsync(2).WaitAsync(Limit);
        _processes.End(10);
        await Task.Delay(300);
        Assert.False(clearing.IsCompleted);
        _processes.End(11);

        Assert.True(await clearing.WaitAsync(Limit));
        Assert.Equal([10, 11], _processes.Requests.Distinct().Order());
    }

    [Fact]
    [Trait("AC", "older-app.end")]
    public async Task AnOlderAppThatEndsDuringTheQuestion_LetsTheStartGoOn()
    {
        _processes.Add(10, "0.5.0");
        var cleared = await Apps().ClearAsync(DefaultData, _ =>
        {
            _processes.End(10);
            return Task.FromResult(true);
        }).WaitAsync(Limit);

        Assert.True(cleared);
    }

    [Fact]
    [Trait("AC", "older-app.keep")]
    public async Task Canceled_LeavesTheOlderAppAlone()
    {
        _processes.Add(10, "0.5.0");

        Assert.False(await ClearAsync(DefaultData, answer: false));
        Assert.Single(_asked);
        Assert.Empty(_processes.Requests);
    }

    [Fact]
    [Trait("AC", "older-app.no-end")]
    public async Task AnOlderAppThatDoesNotEnd_IsATimeout()
    {
        _processes.Add(10, "0.5.0");

        await Assert.ThrowsAsync<TimeoutException>(() => ClearAsync(DefaultData, answer: true, endLimit: TimeSpan.FromMilliseconds(300)));
        Assert.True(_processes.IsRunning(10));
    }

    [Fact]
    [Trait("AC", "older-app.conversations")]
    public async Task TheQuestion_CountsTheConversationsOfTheOlderAppsOnly()
    {
        _processes.Add(10, "0.3.0");
        _processes.Add(11, "0.5.0");
        _processes.Add(20, "0.3.0", "--mcp-permission", "--pipe", "sforge-app-permission-10", "--session", "a");
        _processes.Add(21, "0.5.0", "--mcp-permission", "--pipe", "sforge-app-permission-11", "--session", "b");
        _processes.Add(22, "0.5.0", "--mcp-permission", "--pipe", "sforge-app-permission-11", "--session", "c");
        _processes.Add(23, "0.5.0", "--mcp-permission", "--pipe", "sforge-app-permission-110", "--session", "d");

        await ClearAsync(DefaultData, answer: false);

        Assert.Equal([3], _asked);
    }

    private void AssertNothingHappened()
    {
        Assert.Empty(_asked);
        Assert.Empty(_processes.Requests);
    }

    private OlderApps Apps(TimeSpan? settle = null, TimeSpan? endLimit = null) =>
        new(_processes, Own, Profile) { Settle = settle ?? TimeSpan.FromMilliseconds(20), EndLimit = endLimit ?? Limit };

    private Task<bool> ClearAsync(string dataRoot, bool answer, TimeSpan? settle = null, TimeSpan? endLimit = null) =>
        Apps(settle, endLimit).ClearAsync(dataRoot, conversations =>
        {
            _asked.Add(conversations);
            return Task.FromResult(answer);
        }).WaitAsync(Limit);

    private sealed class FakeProcesses : IAppProcesses
    {
        private readonly ConcurrentDictionary<int, AppProcess> _running = new();
        private readonly ConcurrentQueue<int> _requests = new();

        public IReadOnlyCollection<int> Requests => _requests;

        public void Add(int id, string? version, params string[] arguments) => _running[id] = new AppProcess(id, version, arguments);

        public void AddUnreadable(int id, string version) => _running[id] = new AppProcess(id, version, null);

        public void End(int id) => _running.TryRemove(id, out _);

        public async Task RequestedAsync(int processes)
        {
            while (_requests.Distinct().Count() < processes)
            {
                await Task.Delay(10);
            }
        }

        public IReadOnlyList<AppProcess> List() => [.. _running.Values];

        public bool IsRunning(int id) => _running.ContainsKey(id);

        public void RequestEnd(int id) => _requests.Enqueue(id);
    }
}
