using System.Diagnostics;
using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>The priority of the programs the app starts for its agents, with real processes.</summary>
public sealed class InteractiveProcessPriorityTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    [Fact]
    [Trait("AC", "chat-session.low-priority")]
    public async Task Start_ProgramAndItsLaterChild_RunBelowNormal()
    {
        // cmd waits for a line before it starts the child, so the child starts after the program's priority is read.
        using var started = new InteractiveProcessStarter().Start(Cmd(
            "set /p line= & powershell -NoProfile -Command (Get-Process -Id $PID).PriorityClass"));
        try
        {
            using (var program = Process.GetProcessById(started.Id))
            {
                Assert.Equal(ProcessPriorityClass.BelowNormal, program.PriorityClass);
            }

            await started.StandardInput.WriteLineAsync("go");
            started.StandardInput.Close();
            var child = await started.StandardOutput.ReadToEndAsync().WaitAsync(Limit);

            Assert.Equal("BelowNormal", child.Trim());
        }
        finally
        {
            started.KillTree();
        }
    }

    [Fact]
    [Trait("AC", "chat-session.priority-failure")]
    public async Task TryLower_ProcessThatEnded_ReportsFalse()
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 3") { UseShellExecute = false, CreateNoWindow = true })!;
        await process.WaitForExitAsync().WaitAsync(Limit);

        Assert.False(ProcessPriority.TryLower(process));
    }

    [Fact]
    [Trait("AC", "chat-session.priority-failure")]
    public void TryLower_ProcessWithoutAccess_ReportsFalse()
    {
        // The System process: nobody may change it, not even an administrator.
        using var system = Process.GetProcessById(4);

        Assert.False(ProcessPriority.TryLower(system));
    }

    private static InteractiveProcessRequest Cmd(string command) => new(
        "cmd.exe",
        ["/c", command],
        Path.GetTempPath(),
        new SystemEnvironmentSource().GetCurrent().ToDictionary(v => v.Key, v => (string?)v.Value, StringComparer.OrdinalIgnoreCase));
}
