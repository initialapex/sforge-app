using System.IO;
using Sforge.App.Core.Instance;

namespace Sforge.App.Core.Tests.Instance;

/// <summary>Starts that meet an app at an unlucky moment.</summary>
public sealed class AppInstanceEndingTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-instance-tests", Guid.NewGuid().ToString("N"));
    private readonly List<AppInstance> _instances = [];

    public void Dispose() => _instances.ForEach(i => i.Dispose());

    [Fact]
    public async Task AStartWhileTheAppEnds_WaitsForTheFolder_InsteadOfHandingOver()
    {
        var first = Instance(_data);
        var requests = 0;
        first.Requested += (_, _) => requests++;
        await StartAsync(first);
        first.BeginEnd();

        var next = StartAsync(Instance(_data));
        await Task.Delay(300);
        Assert.False(next.IsCompleted);
        first.Dispose();

        Assert.Equal(InstanceOutcome.First, await next);
        Assert.Equal(0, requests);
    }

    [Fact]
    public async Task TheSameFolderWrittenAnotherWay_IsTheSameFolder()
    {
        await StartAsync(Instance(_data));

        Assert.Equal(InstanceOutcome.HandedOver, await StartAsync(Instance(_data.ToUpperInvariant() + @"\")));
        Assert.Equal(InstanceOutcome.HandedOver, await StartAsync(Instance(Path.Combine(_data, "x", ".."))));
    }

    [Fact]
    public async Task ManyStartsAtOnce_LeaveOneApp()
    {
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => StartAsync(Instance(_data)))));

        Assert.Single(outcomes, InstanceOutcome.First);
        Assert.Equal(7, outcomes.Count(o => o == InstanceOutcome.HandedOver));
    }

    private AppInstance Instance(string data)
    {
        var instance = new AppInstance(data, "0.6.0");
        lock (_instances)
        {
            _instances.Add(instance);
        }

        return instance;
    }

    private static Task<InstanceOutcome> StartAsync(AppInstance instance) =>
        instance.StartAsync(new LaunchRequest(null, null), _ => Task.FromResult(false)).WaitAsync(Limit);
}
