using System.ComponentModel;
using System.Diagnostics;
using Sforge.App.Services.Ui;

namespace Sforge.App.Tests.Services;

// The new run starts only when App.OnExit asks for it, after the old run's exit work (restart-*).
public class AppRelauncherTests
{
    private readonly List<ProcessStartInfo> _started = [];
    private int _shutdowns;

    private AppRelauncher Create(Func<ProcessStartInfo, IDisposable?>? start = null) =>
        new(() => _shutdowns++, start ?? (info =>
        {
            _started.Add(info);
            return null;
        }));

    [Fact]
    public void Relaunch_ShutsDownWithoutStartingTheNewRun()
    {
        var relauncher = Create();

        relauncher.Relaunch(["--data-dir", @"C:\data"]);

        Assert.Equal(1, _shutdowns);
        Assert.Empty(_started);
    }

    [Fact]
    public void StartPending_StartsTheRecordedArgumentsOnce()
    {
        var relauncher = Create();
        relauncher.Relaunch(["--data-dir", @"C:\my data", "--claude-args", "A B"]);

        relauncher.StartPending();
        relauncher.StartPending();

        var info = Assert.Single(_started);
        Assert.Equal(new[] { "--data-dir", @"C:\my data", "--claude-args", "A B" }, info.ArgumentList);
        Assert.False(info.UseShellExecute);
    }

    [Fact]
    public void StartPending_WithoutRelaunch_StartsNothing()
    {
        Create().StartPending();

        Assert.Empty(_started);
    }

    [Fact]
    public void StartPending_WhenTheStartFails_DoesNotThrow()
    {
        var relauncher = Create(_ => throw new Win32Exception(2));
        relauncher.Relaunch([]);

        relauncher.StartPending();
    }
}
