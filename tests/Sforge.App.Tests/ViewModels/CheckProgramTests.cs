using Sforge.App.Core.Checks;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The program to check: when it is opened, what the line above the cards says, and how it is closed.</summary>
public sealed class CheckProgramTests
{
    private const string Command = "dotnet run --project src/App";
    private static readonly ProgramLook Building = new(false, true, null, "Restoring\nBuilding App");
    private static readonly ProgramLook Open = new(true, true, null, "Building App\nready");
    private static readonly ProgramLook Closed = new(false, false, 0, "Building App\nready");

    private readonly ChecksHarness _h = new("m1") { RunCommand = Command };

    private FakeProgramRun Run => _h.Programs.Runs[^1];

    private CheckProgramViewModel Program(string phase = "verify") => _h.Listed(phase: phase).Shown().Program;

    private void Look(ProgramLook look)
    {
        Run.Now = look;
        Pass(2);
    }

    private void Pass(double seconds) => _h.H.Time.Advance(TimeSpan.FromSeconds(seconds));

    private CheckProgramViewModel Opened()
    {
        var program = Program();
        program.OpenCommand.Execute(null);
        Look(Open);
        Assert.Equal((CheckProgramState.Running, "程式已開啟"), (program.State, program.Text));
        return program;
    }

    [Fact]
    [Trait("AC", "open-program.start-opens")]
    public void Open_RunsTheCommandInTheWorktree()
    {
        var program = Program();
        Assert.Equal((CheckProgramState.Ready, "程式還沒開啟"), (program.State, program.Text));

        program.OpenCommand.Execute(null);

        Assert.Equal((Command, ChecksHarness.Worktree), Assert.Single(_h.Programs.Started));
        Assert.Equal(CheckProgramState.Opening, program.State);
    }

    [Fact]
    [Trait("AC", "open-program.start-again")]
    public void OpeningAgain_WhileItOpensOrRuns_StartsNothing()
    {
        var program = Program();
        program.OpenCommand.Execute(null);
        program.OpenCommand.Execute(null);
        Assert.Single(_h.Programs.Started);

        Look(Open);
        program.OpenCommand.Execute(null);

        Assert.Single(_h.Programs.Started);
        Assert.Equal(CheckProgramState.Running, program.State);
    }

    [Fact]
    [Trait("AC", "open-program.tracking")]
    public void WithoutAWindow_ItStaysOpening_WithTheSecondsAndTheLastLine()
    {
        var program = Program();
        program.OpenCommand.Execute(null);
        Look(Building);
        Pass(40);

        Assert.Equal(CheckProgramState.Opening, program.State);
        Assert.Contains("42", program.TimeText, StringComparison.Ordinal);
        Assert.Equal("Building App", program.LastLine);

        Pass(3600);
        Assert.Equal(CheckProgramState.Opening, program.State);
        Look(Open);
        Assert.Equal(CheckProgramState.Running, program.State);
        Assert.Contains(ChecksHarness.A[..7], program.VersionText, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "open-program.tracking")]
    public void ACommandThatEndsWellWithoutAWindow_IsDone()
    {
        var program = Program();
        program.OpenCommand.Execute(null);
        Look(Closed);

        Assert.Equal((CheckProgramState.Done, "啟動指令已執行完"), (program.State, program.Text));
        program.OpenCommand.Execute(null);
        Assert.Equal(2, _h.Programs.Started.Count);
    }

    [Fact]
    [Trait("AC", "open-program.tracking")]
    public void ACommandThatEndsBeforeTheWindowOfItsProgram_StillOpensIt()
    {
        var program = Program();
        program.OpenCommand.Execute(null);
        Look(new ProgramLook(false, true, 0, string.Empty));
        Assert.Equal(CheckProgramState.Opening, program.State);

        Look(new ProgramLook(true, true, 0, string.Empty));
        Assert.Equal(CheckProgramState.Running, program.State);
    }

    [Fact]
    [Trait("AC", "open-program.failure")]
    public void ACommandThatFails_SaysItsCodeAndLastLine_AndCanBeRetried()
    {
        var program = Program();
        program.OpenCommand.Execute(null);
        Look(new ProgramLook(false, false, 9, "Building App\nerror CS1002: ; expected\n"));

        Assert.Equal((CheckProgramState.Failed, "程式沒有開起來"), (program.State, program.Text));
        Assert.Contains("9", program.Detail, StringComparison.Ordinal);
        Assert.Equal("error CS1002: ; expected", program.LastLine);

        program.CopyCommand.Execute(null);
        Assert.Contains("error CS1002: ; expected", _h.Clipboard.Text, StringComparison.Ordinal);

        program.RetryCommand.Execute(null);
        Assert.Equal(2, _h.Programs.Started.Count);
        Assert.Equal(CheckProgramState.Opening, program.State);
    }

    [Fact]
    [Trait("AC", "open-program.failure")]
    public void ACommandThatCannotBeStarted_SaysWhy()
    {
        _h.Programs.Error = "Access is denied";
        var program = Program();
        program.OpenCommand.Execute(null);

        Assert.Equal(CheckProgramState.Failed, program.State);
        Assert.Contains("Access is denied", program.Detail, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "open-program.failure")]
    public void AProgramThatEndsBadly_IsNotTakenForAClosedOne()
    {
        var program = Opened();
        Look(new ProgramLook(false, false, -532462766, "Unhandled exception."));

        Assert.Equal((CheckProgramState.Crashed, "程式意外結束"), (program.State, program.Text));
        Assert.Contains("-532462766", program.Detail, StringComparison.Ordinal);
        Assert.Equal("Unhandled exception.", program.LastLine);
    }

    [Fact]
    [Trait("AC", "open-program.cancel")]
    public void Cancel_StopsTheCommand_AndTheProgramIsNotOpen()
    {
        var program = Program();
        program.OpenCommand.Execute(null);
        Look(Building);
        program.CancelCommand.Execute(null);
        Pass(2);

        Assert.Equal(1, Run.Stopped);
        Assert.Equal(CheckProgramState.Ready, program.State);
    }

    [Fact]
    [Trait("AC", "open-program.outdated")]
    public void ANewHead_MarksTheOpenProgramAsOld()
    {
        var program = Opened();
        _h.Read(ChecksHarness.B);

        Assert.Equal((CheckProgramState.Outdated, "開著的程式是舊版"), (program.State, program.Text));
        Assert.Contains(ChecksHarness.A[..7], program.VersionText, StringComparison.Ordinal);
        Assert.Contains(ChecksHarness.B[..7], program.VersionText, StringComparison.Ordinal);
        Assert.True(program.ReopenCommand.CanExecute(null));

        program.OpenCommand.Execute(null);
        Assert.Single(_h.Programs.Started);
    }

    [Fact]
    [Trait("AC", "open-program.outdated")]
    public void AProgramThatTheDeveloperClosed_IsNotOpen()
    {
        var program = Opened();
        Look(Closed);

        Assert.Equal((CheckProgramState.Ready, "程式還沒開啟"), (program.State, program.Text));
    }

    [Fact]
    [Trait("AC", "open-program.reopen")]
    public void Reopen_AsksToClose_ThenOpensTheNewVersion()
    {
        var program = Opened();
        _h.Read(ChecksHarness.B);
        var old = Run;
        program.ReopenCommand.Execute(null);
        Assert.Equal((1, 0), (old.AskedToClose, old.Stopped));
        Assert.Single(_h.Programs.Started);

        // How it ended does not matter: the developer wanted it closed.
        old.Now = new ProgramLook(false, false, 3, string.Empty);
        Pass(2);
        Assert.Equal(2, _h.Programs.Started.Count);
        Look(Open);
        Assert.Equal(CheckProgramState.Running, program.State);
        Assert.Contains(ChecksHarness.B[..7], program.VersionText, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "open-program.reopen")]
    public void AProgramThatDoesNotClose_IsLeftAlone_AndReopensOnceItIsClosed()
    {
        var program = Opened();
        var old = Run;
        program.ReopenCommand.Execute(null);
        Pass(4);
        Assert.NotEqual(CheckProgramState.NotClosing, program.State);
        Pass(3);

        Assert.Equal((CheckProgramState.NotClosing, "程式還沒關閉"), (program.State, program.Text));
        Assert.Equal(0, old.Stopped);
        Assert.Single(_h.Programs.Started);

        old.Now = Closed;
        Pass(2);
        Assert.Equal(2, _h.Programs.Started.Count);
    }

    [Fact]
    [Trait("AC", "open-program.reopen")]
    public void NotReopeningAfterAll_StartsNothingWhenItCloses()
    {
        var program = Opened();
        program.ReopenCommand.Execute(null);
        Pass(7);
        program.CancelCommand.Execute(null);

        Assert.Equal((CheckProgramState.Running, 0), (program.State, Run.Stopped));
        Look(Closed);
        Assert.Equal(CheckProgramState.Ready, program.State);
        Assert.Single(_h.Programs.Started);
    }

    [Fact]
    [Trait("AC", "open-program.app-exit")]
    public async Task TheEndOfTheApp_LeavesTheProgramAlone()
    {
        Opened();
        await _h.Desk.LeaveAllAsync(isEnd: true);

        Assert.Equal((0, 0), (Run.Stopped, Run.AskedToClose));
    }

    [Theory]
    [Trait("AC", "open-program.phases")]
    [InlineData("implement", false)]
    [InlineData("verify", true)]
    [InlineData("integrate", true)]
    [InlineData("pr", true)]
    public void TheLine_ShowsInThePhasesInWhichCasesAreJudged(string phase, bool isShown) =>
        Assert.Equal(isShown, Program(phase).IsShown);

    [Fact]
    [Trait("AC", "open-program.setting")]
    public void WithoutARunCommand_ThereIsNoLine()
    {
        _h.RunCommand = null;
        var program = Program();
        Assert.False(program.IsShown);

        program.OpenCommand.Execute(null);
        Assert.Empty(_h.Programs.Started);
    }
}
