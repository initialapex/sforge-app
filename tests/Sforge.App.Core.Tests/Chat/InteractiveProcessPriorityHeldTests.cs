using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>
/// MSBuild's reused nodes put themselves back to normal priority after a build, and the compiler server starts at
/// normal: what claude starts must stay below normal all the same.
/// </summary>
public sealed class InteractiveProcessPriorityHeldTests
{
    [Fact]
    [Trait("AC", "chat-session.priority-held")]
    public async Task Start_ChildThatRaisesItsPriority_StaysBelowNormal()
    {
        const string raise = "$p = Get-Process -Id $PID; try { $p.PriorityClass = 'Normal' } catch { }; $p.Refresh(); $p.PriorityClass";
        using var started = new InteractiveProcessStarter().Start(new InteractiveProcessRequest(
            "cmd.exe",
            ["/c", $"set /p line= & powershell -NoProfile -Command {raise}"],
            Path.GetTempPath(),
            new SystemEnvironmentSource().GetCurrent().ToDictionary(v => v.Key, v => (string?)v.Value, StringComparer.OrdinalIgnoreCase)));
        try
        {
            await started.StandardInput.WriteLineAsync("go");
            started.StandardInput.Close();
            var child = await started.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(30));

            Assert.Equal("BelowNormal", child.Trim());
        }
        finally
        {
            started.KillTree();
        }
    }
}
