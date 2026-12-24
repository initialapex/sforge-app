using Sforge.App.Core.Checks;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Judging one manual case on its card.</summary>
public sealed class ManualCheckCardTests
{
    private readonly ChecksHarness _h = new ChecksHarness("m1").Listed();

    private ManualCheckCardViewModel Card() => _h.Shown().Cards.Single();

    [Fact]
    [Trait("AC", "manual-check.pass-undo")]
    public void Pass_IsWrittenOnceAfterFiveSeconds()
    {
        var card = Card();
        card.PassCommand.Execute(null);

        Assert.Equal(ManualCheckState.PassPending, card.State);
        _h.H.Time.Advance(TimeSpan.FromSeconds(4.9));
        Assert.Empty(_h.Recorder.Calls);

        _h.H.Time.Advance(TimeSpan.FromSeconds(0.1));
        Assert.Equal(CheckVerdict.Pass, Assert.Single(_h.Recorder.Calls).Verdict);
        Assert.Equal((ManualCheckState.Passed, "通過"), (card.State, card.ResultText));

        _h.H.Time.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(_h.Recorder.Calls);
    }

    [Fact]
    [Trait("AC", "manual-check.pass-undo")]
    public void Undo_WritesNothing()
    {
        var card = Card();
        card.PassCommand.Execute(null);
        _h.H.Time.Advance(TimeSpan.FromSeconds(3));
        card.UndoCommand.Execute(null);
        _h.H.Time.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal((ManualCheckState.Waiting, "等你檢查"), (card.State, card.ResultText));
        Assert.Empty(_h.Recorder.Calls);
    }

    [Fact]
    [Trait("AC", "manual-check.fail-needs-note")]
    public void Fail_NeedsWhatTheDeveloperSaw()
    {
        var card = Card();
        card.FailCommand.Execute(null);

        Assert.Equal(ManualCheckState.WritingFailure, card.State);
        Assert.False(card.SendFailCommand.CanExecute(null));
        card.Seen = "   ";
        Assert.False(card.SendFailCommand.CanExecute(null));

        card.Seen = "The check mark is missing";
        card.CancelFailCommand.Execute(null);
        Assert.Equal(ManualCheckState.Waiting, card.State);
        card.FailCommand.Execute(null);
        Assert.Equal("The check mark is missing", card.Seen);
        Assert.Empty(_h.Recorder.Calls);

        card.SendFailCommand.Execute(null);
        var call = Assert.Single(_h.Recorder.Calls);
        Assert.Equal((CheckVerdict.Fail, "The check mark is missing"), (call.Verdict, call.Note));
        Assert.Equal((ManualCheckState.Failed, "不通過", "The check mark is missing"), (card.State, card.ResultText, card.Note));
    }

    [Fact]
    [Trait("AC", "manual-check.record-command")]
    public void TheVerdict_NamesTheWorktreeAndTheVersionOfTheCard()
    {
        var card = Card();
        Assert.Equal(ChecksHarness.A[..7], card.CommitText);
        card.PassCommand.Execute(null);
        _h.WaitForTheUndo();

        var call = Assert.Single(_h.Recorder.Calls);
        Assert.Equal((ChecksHarness.Worktree, "m1", ChecksHarness.A), (call.Worktree, call.CaseId, call.Commit));
    }

    [Fact]
    [Trait("AC", "manual-check.head-moved")]
    public void TheCliRefusesTheVersion_TheCardAsksForANewCheck()
    {
        var card = Card();
        _h.Recorder.Next = new CheckRecordResult(CheckRecordStatus.HeadMoved, ChecksHarness.B);
        card.FailCommand.Execute(null);
        card.Seen = "Half a sentence";
        card.SendFailCommand.Execute(null);

        Assert.Equal(ManualCheckState.Stale, card.State);
        Assert.Contains("程式已更新，請重新檢查", card.StaleText);
        Assert.Contains(ChecksHarness.A[..7], card.StaleText);
        Assert.Contains(ChecksHarness.B[..7], card.StaleText);
        Assert.False(card.PassCommand.CanExecute(null));
        Assert.False(card.SendFailCommand.CanExecute(null));
        Assert.Equal("Half a sentence", card.Seen);

        _h.Recorder.Next = new CheckRecordResult(CheckRecordStatus.Recorded);
        card.RepinCommand.Execute(null);
        Assert.Equal(ChecksHarness.B[..7], card.CommitText);
        Assert.True(card.PassCommand.CanExecute(null));
        card.PassCommand.Execute(null);
        _h.WaitForTheUndo();
        Assert.Equal(ChecksHarness.B, _h.Recorder.Calls[^1].Commit);
    }

    [Fact]
    [Trait("AC", "manual-check.head-moved")]
    public void ANewHeadWhilePassIsPending_IsNotTakenForTheOldCheck()
    {
        var card = Card();
        card.PassCommand.Execute(null);
        _h.Read(ChecksHarness.B);
        _h.WaitForTheUndo();

        Assert.Equal((ManualCheckState.Stale, ChecksHarness.A[..7]), (card.State, card.CommitText));
        Assert.DoesNotContain(_h.Recorder.Calls, c => c.Commit == ChecksHarness.B);
    }

    [Fact]
    [Trait("AC", "manual-check.old-cli")]
    public void AnOldCli_IsSaidBeforeTheCheck_AndNothingCanBeJudged()
    {
        _h.Recorder.IsSupported = false;
        var card = Card();

        Assert.Equal(ManualCheckState.CliTooOld, card.State);
        Assert.Contains("sforge", card.ErrorText);
        Assert.Contains("更新", card.ErrorText);
        Assert.False(card.PassCommand.CanExecute(null));
        Assert.False(card.FailCommand.CanExecute(null));
        Assert.Empty(_h.Recorder.Calls);
    }

    [Fact]
    [Trait("AC", "manual-check.error-stays")]
    public void AFailedRecord_StaysUntilARetryWorks()
    {
        var card = Card();
        _h.Recorder.Next = new CheckRecordResult(CheckRecordStatus.Failed, Message: "verify.json is busy");
        card.PassCommand.Execute(null);
        _h.WaitForTheUndo();

        Assert.Equal(ManualCheckState.RecordFailed, card.State);
        Assert.Contains("通過", card.ErrorText);
        Assert.Contains("verify.json is busy", card.ErrorText);
        _h.Read();
        _h.H.Time.Advance(TimeSpan.FromMinutes(5));
        Assert.Contains("verify.json is busy", card.ErrorText);

        _h.Recorder.Next = new CheckRecordResult(CheckRecordStatus.Recorded);
        card.RetryCommand.Execute(null);
        Assert.Equal((ManualCheckState.Passed, null), (card.State, card.ErrorText));
        Assert.Equal([CheckVerdict.Pass, CheckVerdict.Pass], _h.Recorder.Calls.Select(c => c.Verdict));
    }

    [Fact]
    [Trait("AC", "manual-check.error-stays")]
    public void ClosingTheError_LeavesTheCaseToCheck()
    {
        var card = Card();
        _h.Recorder.Next = new CheckRecordResult(CheckRecordStatus.Failed, Message: "verify.json is busy");
        card.PassCommand.Execute(null);
        _h.WaitForTheUndo();
        card.CloseErrorCommand.Execute(null);

        Assert.Equal((ManualCheckState.Waiting, null), (card.State, card.ErrorText));
        Assert.Single(_h.Recorder.Calls);
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("integrate")]
    [InlineData("pr")]
    [Trait("AC", "manual-check.observation")]
    public void AnAgentsObservation_ShowsOnACardThatStillWaits(string phase)
    {
        var h = new ChecksHarness("m1").Listed(phase: phase);
        h.Read(results: Result("m1", "INCONCLUSIVE", "manual", note: "The window opened in 2 s"));
        var card = h.Shown().Cards.Single();

        Assert.Equal((ManualCheckState.Waiting, "The window opened in 2 s"), (card.State, card.Observation));
        Assert.True(card.PassCommand.CanExecute(null));
        Assert.Equal("1 等你檢查", h.Page().ChecksWaitingBadge);
    }

    [Fact]
    [Trait("AC", "manual-check.observation")]
    public void AnAgentsFailure_IsNotTheDevelopersToJudge()
    {
        _h.Read(results: Result("m1", "FAIL", "manual", note: "It crashed"));
        var card = Card();

        Assert.Equal((ManualCheckState.FailedByAgent, "不通過", "It crashed"), (card.State, card.ResultText, card.Note));
        Assert.False(card.PassCommand.CanExecute(null));
        Assert.False(card.FailCommand.CanExecute(null));
        Assert.Null(_h.Page().ChecksWaitingBadge);
    }

    [Fact]
    [Trait("AC", "manual-check.leave-writes-now")]
    public void LeavingThePage_WritesThePassAtOnce()
    {
        var page = _h.Page();
        page.ManualChecks!.Cards.Single().PassCommand.Execute(null);
        Assert.Empty(_h.Recorder.Calls);

        page.IsShown = false;
        Assert.Equal(CheckVerdict.Pass, Assert.Single(_h.Recorder.Calls).Verdict);
        _h.WaitForTheUndo();
        Assert.Single(_h.Recorder.Calls);
    }

    [Fact]
    [Trait("AC", "manual-check.leave-scope")]
    public void AnotherTab_WritesThePassAtOnce()
    {
        var page = _h.Page();
        page.ManualChecks!.Cards.Single().PassCommand.Execute(null);

        page.SelectedTab = DetailTab.Summary;
        Assert.Single(_h.Recorder.Calls);
        _h.WaitForTheUndo();
        Assert.Single(_h.Recorder.Calls);
    }

    [Fact]
    [Trait("AC", "manual-check.leave-scope")]
    public async Task TheTrayOrTheEndOfTheApp_WritesThePass_AndCanBeWaitedFor()
    {
        _h.Recorder.Gate = new TaskCompletionSource();
        Card().PassCommand.Execute(null);

        var left = _h.Desk.LeaveAllAsync();
        Assert.Single(_h.Recorder.Calls);
        Assert.False(left.IsCompleted);

        _h.Recorder.Gate.SetResult();
        await left.WaitAsync(TimeSpan.FromSeconds(5));
        _h.WaitForTheUndo();
        Assert.Single(_h.Recorder.Calls);
    }

    [Fact]
    [Trait("AC", "manual-check.return-version")]
    public void ComingBackAfterAnUpdate_KeepsTheVersionThatWasChecked_UntilARestart()
    {
        var page = _h.Page();
        Assert.Equal(ChecksHarness.A[..7], page.ManualChecks!.Cards.Single().CommitText);
        page.IsShown = false;
        _h.Read(ChecksHarness.B);

        page.Open(ChecksHarness.Id);
        page.IsShown = true;
        var card = page.ManualChecks!.Cards.Single();
        Assert.Equal((ManualCheckState.Stale, ChecksHarness.A[..7]), (card.State, card.CommitText));

        var afterRestart = _h.NewDesk().For(null, ChecksHarness.Id);
        afterRestart.Enter();
        var fresh = afterRestart.Cards.Single();
        Assert.Equal((ManualCheckState.Waiting, ChecksHarness.B[..7], null), (fresh.State, fresh.CommitText, fresh.StaleText));
    }
}
