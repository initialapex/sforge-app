using System.IO;
using Sforge.App.Core.Instance;

namespace Sforge.App.Core.Tests.Instance;

/// <summary>One app per data folder: a later start hands over, a newer version asks first.</summary>
public sealed class AppInstanceTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly string _data = NewFolder();
    private readonly string _otherData = NewFolder();
    private readonly List<AppInstance> _instances = [];
    private int _asked;

    public void Dispose()
    {
        _instances.ForEach(i => i.Dispose());
        Directory.Delete(_data, recursive: true);
        Directory.Delete(_otherData, recursive: true);
    }

    [Theory]
    [InlineData(@"C:\work\app", null)]
    [InlineData(@"C:\work\app", "g1")]
    [InlineData(null, null)]
    [Trait("AC", "single-instance.handover")]
    public async Task ASecondStart_HandsItsRequestToTheFirst_AndEnds(string? repo, string? group)
    {
        var first = Instance(_data, "0.6.0");
        var received = new TaskCompletionSource<LaunchRequest>(TaskCreationOptions.RunContinuationsAsynchronously);
        first.Requested += (_, request) => received.TrySetResult(request);
        Assert.Equal(InstanceOutcome.First, await Start(first));
        var before = Snapshot(_data);

        var outcome = await Start(Instance(_data, "0.6.0"), new LaunchRequest(repo, group));

        Assert.Equal(InstanceOutcome.HandedOver, outcome);
        Assert.Equal(new LaunchRequest(repo, group), await received.Task.WaitAsync(Limit));
        Assert.Equal(0, _asked);
        Assert.Equal(before, Snapshot(_data));
    }

    [Fact]
    [Trait("AC", "single-instance.handover")]
    public async Task TwoDataFolders_HaveAnAppEach()
    {
        Assert.Equal(InstanceOutcome.First, await Start(Instance(_data, "0.6.0")));
        Assert.Equal(InstanceOutcome.First, await Start(Instance(_otherData, "0.6.0")));
    }

    [Fact]
    [Trait("AC", "single-instance.handover")]
    public async Task AfterTheFirstEnded_TheNextStartIsTheFirst()
    {
        var first = Instance(_data, "0.6.0");
        Assert.Equal(InstanceOutcome.First, await Start(first));

        first.Dispose();

        Assert.Equal(InstanceOutcome.First, await Start(Instance(_data, "0.6.0")));
    }

    [Fact]
    [Trait("AC", "single-instance.old-version")]
    public async Task ANewerVersion_Asks_AndGoesOnOnlyAfterTheOlderOneEnded()
    {
        var older = Instance(_data, "0.6.0");
        older.AgentsAtWork = () => 1;
        var ended = false;
        older.EndRequested += (_, _) => _ = Task.Run(async () =>
        {
            // The app ends its agents first.
            await Task.Delay(300);
            ended = true;
            older.Dispose();
        });
        Assert.Equal(InstanceOutcome.First, await Start(older));
        var atWork = -1;

        var outcome = await Instance(_data, "0.7.0").StartAsync(new LaunchRequest(@"C:\work\app", null), n =>
        {
            atWork = n;
            return Task.FromResult(true);
        }).WaitAsync(Limit);

        Assert.Equal(InstanceOutcome.First, outcome);
        Assert.Equal(1, atWork);
        Assert.True(ended);
    }

    [Fact]
    [Trait("AC", "single-instance.old-version")]
    public async Task ANewerVersion_ThatIsCanceled_LeavesTheOlderOneRunning()
    {
        var older = Instance(_data, "0.6.0");
        var endRequests = 0;
        var requests = 0;
        older.EndRequested += (_, _) => endRequests++;
        older.Requested += (_, _) => requests++;
        Assert.Equal(InstanceOutcome.First, await Start(older));

        var outcome = await Instance(_data, "0.7.0").StartAsync(new LaunchRequest(null, null), _ => Task.FromResult(false)).WaitAsync(Limit);

        Assert.Equal(InstanceOutcome.Canceled, outcome);
        Assert.Equal((0, 0), (endRequests, requests));
        Assert.Equal(InstanceOutcome.HandedOver, await Start(Instance(_data, "0.6.0")));
    }

    [Fact]
    [Trait("AC", "single-instance.old-version")]
    public async Task AnOlderVersion_HandsOverToTheNewerOne_WithoutAsking()
    {
        Assert.Equal(InstanceOutcome.First, await Start(Instance(_data, "0.10.0")));

        Assert.Equal(InstanceOutcome.HandedOver, await Start(Instance(_data, "0.9.0")));
        Assert.Equal(0, _asked);
    }

    private AppInstance Instance(string data, string version)
    {
        var instance = new AppInstance(data, version);
        _instances.Add(instance);
        return instance;
    }

    private Task<InstanceOutcome> Start(AppInstance instance, LaunchRequest? request = null) =>
        instance.StartAsync(request ?? new LaunchRequest(null, null), _ =>
        {
            _asked++;
            return Task.FromResult(false);
        }).WaitAsync(Limit);

    private static string NewFolder() =>
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "sforge-instance-tests", Guid.NewGuid().ToString("N"))).FullName;

    private static (string, DateTime)[] Snapshot(string folder) =>
        [.. Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => (f, File.GetLastWriteTimeUtc(f)))];
}
