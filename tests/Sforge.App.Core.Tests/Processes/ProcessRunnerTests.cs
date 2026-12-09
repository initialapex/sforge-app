using System.Diagnostics;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Tests.Processes;

/// <summary>The real runner against powershell.exe, which every Windows machine has.</summary>
public sealed class ProcessRunnerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sforge-app-runner-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static ProcessRequest PowerShell(string command, TimeSpan timeout, string? cwd = null) =>
        new("powershell.exe", ["-NoProfile", "-Command", command], cwd, timeout);

    [Fact]
    [Trait("AC", "cli.json-client")]
    public async Task Run_ReadsOutputExitCodeAndWorkingFolder()
    {
        var result = await new ProcessRunner().RunAsync(PowerShell("(Get-Location).Path; [Console]::Error.WriteLine('e'); exit 3", TimeSpan.FromSeconds(60), _folder));

        Assert.True(result.Started);
        Assert.False(result.TimedOut);
        Assert.Equal(3, result.ExitCode);
        Assert.Equal(_folder, result.StdOut.Trim());
        Assert.Equal("e", result.StdErr.Trim());
    }

    [Fact]
    [Trait("AC", "cli.json-client")]
    public async Task Run_PastTheTimeout_StopsTheProcess()
    {
        var pidFile = Path.Combine(_folder, "pid.txt");
        var clock = Stopwatch.StartNew();

        var result = await new ProcessRunner().RunAsync(PowerShell($"$PID | Out-File -Encoding ascii '{pidFile}'; Start-Sleep -Seconds 60", TimeSpan.FromSeconds(3)));

        Assert.True(result.TimedOut);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"took {clock.Elapsed}");
        var pid = int.Parse(File.ReadAllText(pidFile).Trim(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.Throws<ArgumentException>(() => Process.GetProcessById(pid));
    }

    [Fact]
    [Trait("AC", "cli.json-client")]
    public async Task Run_MissingProgram_DidNotStart()
    {
        var result = await new ProcessRunner().RunAsync(new ProcessRequest(Path.Combine(_folder, "missing.exe"), [], null, TimeSpan.FromSeconds(5)));

        Assert.False(result.Started);
    }
}
