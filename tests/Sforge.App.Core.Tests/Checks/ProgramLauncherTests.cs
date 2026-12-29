using System.ComponentModel;
using System.Diagnostics;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Checks;

/// <summary>Real commands that open a real window, minimized, or none.</summary>
public sealed class ProgramLauncherTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly TempFolder _worktree = new();
    private readonly List<IProgramRun> _runs = [];

    public ProgramLauncherTests()
    {
        // Ends with code 3 once its window was closed.
        _worktree.Write("window.ps1", """
            Add-Type -AssemblyName System.Windows.Forms
            $form = New-Object System.Windows.Forms.Form
            $form.Text = 'sforge-app test window'
            $form.WindowState = 'Minimized'
            Write-Output 'the window opens'
            [System.Windows.Forms.Application]::Run($form)
            exit 3
            """);

        // No window; writes for as long as it runs, and ends by itself.
        _worktree.Write("writer.ps1", """
            Set-Content -Path pid.txt -Value $PID
            foreach ($i in 1..200) {
                [Console]::Out.WriteLine("line $i")
                [Console]::Out.Flush()
                Set-Content -Path count.txt -Value $i
                Start-Sleep -Milliseconds 100
            }
            """);
    }

    public void Dispose()
    {
        foreach (var run in _runs)
        {
            run.Stop();
            run.Dispose();
        }

        if (IdOfWriter() is { } id)
        {
            Kill(id);
        }

        // Windows lets go of the files of an ended process a moment later.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                _worktree.Dispose();
                return;
            }
            catch (Exception ex) when (attempt < 50 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }

    [Theory]
    [Trait("AC", "open-program.tracking")]
    [InlineData("powershell -NoProfile -ExecutionPolicy Bypass -File window.ps1")]
    [InlineData("start \"\" /b powershell -NoProfile -ExecutionPolicy Bypass -File window.ps1")]
    public void TheWindow_IsFound_ThroughWhateverTheCommandStarts(string command)
    {
        var run = Start(command);
        Until(() => run.Look().HasWindow, "the window");

        run.AskToClose();
        Until(() => run.Look() is { HasWindow: false, HasProcesses: false }, "the end of the program");
    }

    [Fact]
    [Trait("AC", "open-program.tracking")]
    public void ACommandWithoutAWindow_EndsWithItsCode()
    {
        var run = Start("echo built");
        Until(() => run.Look().ExitCode is not null, "the end of the command");

        var look = run.Look();
        Assert.Equal((false, 0), (look.HasWindow, look.ExitCode));
        Assert.Contains("built", look.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "open-program.failure")]
    public void AnUnknownCommand_LeavesItsCodeAndWhatItSaid()
    {
        var run = Start("no-such-program-of-sforge");
        Until(() => run.Look().ExitCode is not null, "the end of the command");

        var look = run.Look();
        Assert.NotEqual(0, look.ExitCode);
        Assert.False(look.HasWindow);
        Assert.Contains("no-such-program-of-sforge", look.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "open-program.failure")]
    public void AProgramThatEndsBadlyAfterItsWindow_LeavesItsCode()
    {
        var run = Start("powershell -NoProfile -ExecutionPolicy Bypass -File window.ps1");
        Until(() => run.Look().HasWindow, "the window");
        run.AskToClose();
        Until(() => run.Look().ExitCode is not null, "the end of the program");

        Assert.Equal(3, run.Look().ExitCode);
        Assert.Contains("the window opens", run.Look().Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "open-program.setting")]
    public void TheCommand_RunsInTheWorktree()
    {
        var run = Start("cd");
        Until(() => run.Look().ExitCode is not null, "the end of the command");

        Assert.Contains(_worktree.Path, run.Look().Output, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("AC", "open-program.cancel")]
    public void Stop_EndsTheCommandAndWhatItStarted()
    {
        var run = Start("powershell -NoProfile -ExecutionPolicy Bypass -File writer.ps1");
        Until(() => IdOfWriter() is not null, "the child process");
        var id = IdOfWriter()!.Value;
        Assert.True(IsRunning(id));

        run.Stop();

        Until(() => !IsRunning(id), "the end of the child process");
        Until(() => !run.Look().HasProcesses, "the end of the command");
    }

    [Fact]
    [Trait("AC", "open-program.app-exit")]
    public void LettingGoOfTheRun_LeavesTheProgramRunning_AndItsOutputGoesOn()
    {
        var run = new ProgramLauncher().Start("powershell -NoProfile -ExecutionPolicy Bypass -File writer.ps1", _worktree.Path);
        Until(() => IdOfWriter() is not null && Count() > 0, "the child process");

        run.Dispose();
        var before = Count();

        Until(() => Count() >= before + 5, "more output of the program");
        Assert.True(IsRunning(IdOfWriter()!.Value));
    }

    private static void Until(Func<bool> holds, string what)
    {
        var time = Stopwatch.StartNew();
        while (!holds())
        {
            Assert.True(time.Elapsed < Limit, $"Waited {Limit.TotalSeconds:0} s for {what}.");
            Thread.Sleep(50);
        }
    }

    private static bool IsRunning(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static void Kill(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            if (process.ProcessName.Equals("powershell", StringComparison.OrdinalIgnoreCase))
            {
                process.Kill();
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // It ended on its own.
        }
    }

    private IProgramRun Start(string command)
    {
        var run = new ProgramLauncher().Start(command, _worktree.Path);
        _runs.Add(run);
        return run;
    }

    private int? IdOfWriter() => Number("pid.txt");

    private int Count() => Number("count.txt") ?? 0;

    // Null while the file is missing or half written.
    private int? Number(string file)
    {
        try
        {
            return int.TryParse(File.ReadAllText(Path.Combine(_worktree.Path, file)).Trim(), out var number) ? number : null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}
