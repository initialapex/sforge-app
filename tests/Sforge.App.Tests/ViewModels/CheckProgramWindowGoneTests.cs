using Sforge.App.Core.Checks;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A program that goes to the tray when its window is closed.</summary>
[Trait("AC", "open-program.window-gone")]
public sealed class CheckProgramWindowGoneTests
{
    private static readonly ProgramLook Open = new(true, true, null, string.Empty);
    private static readonly ProgramLook InTray = new(false, true, null, string.Empty);

    private readonly ChecksHarness _h = new("m1") { RunCommand = "tools\\run.cmd" };

    private void Pass(double seconds) => _h.H.Time.Advance(TimeSpan.FromSeconds(seconds));

    // The program was asked to close, and is still there 7 s later without a window.
    private (CheckProgramViewModel Program, FakeProgramRun Run) AskedToClose()
    {
        var program = _h.Listed().Shown().Program;
        program.OpenCommand.Execute(null);
        var run = _h.Programs.Runs[0];
        run.Now = Open;
        Pass(2);
        Assert.True(program.CanSwitch);
        program.ReopenCommand.Execute(null);
        run.Now = InTray;
        Pass(7);
        return (program, run);
    }

    [Fact]
    public void AfterFiveSeconds_TheLineSaysThatTheWindowIsGone_AndEndsNothing()
    {
        var (program, run) = AskedToClose();

        Assert.Equal((CheckProgramState.WindowGone, "程式沒有視窗了"), (program.State, program.Text));
        Assert.Contains("通知區域", program.Detail, StringComparison.Ordinal);
        Assert.True(program.CanCancel);
        Assert.False(program.CanSwitch);
        Assert.Equal(0, run.Stopped);
        Assert.Single(_h.Programs.Started);
    }

    [Fact]
    public void EndAndReopen_EndsTheProgram_AndOpensItAgain()
    {
        var (program, run) = AskedToClose();
        program.EndAndReopenCommand.Execute(null);
        Pass(2);

        Assert.Equal(1, run.Stopped);
        Assert.Equal(2, _h.Programs.Started.Count);
        Assert.Equal(CheckProgramState.Opening, program.State);
    }

    [Fact]
    public void NotReopening_LeavesTheProgram_WithoutAWindowToSwitchTo()
    {
        var (program, run) = AskedToClose();
        program.CancelCommand.Execute(null);
        Pass(2);

        Assert.Equal((CheckProgramState.Running, 0), (program.State, run.Stopped));
        Assert.False(program.CanSwitch);

        run.Now = Open;
        Pass(2);
        Assert.True(program.CanSwitch);
    }
}
