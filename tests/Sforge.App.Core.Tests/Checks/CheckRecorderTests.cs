using Sforge.App.Core.Checks;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Checks;

/// <summary>A verdict is recorded with <c>sforge verify record --commit</c>, for the version the developer inspected.</summary>
public sealed class CheckRecorderTests
{
    private const string Exe = @"C:\t\sforge.exe";
    private const string Repo = @"C:\work\repo";
    private const string Worktree = @"C:\work\repo\.claude\worktrees\w1";
    private const string A = "aaaaaaa111111111111111111111111111111111";
    private const string B = "bbbbbbb222222222222222222222222222222222";

    private const string Recorded = """{"exitCode":0,"message":"m1: PASS at aaaaaaa (by developer).","data":{"caseId":"m1","result":"PASS","commit":"aaaaaaa111111111111111111111111111111111"}}""";

    private const string Moved =
        """{"exitCode":4,"message":"m1 was not recorded.","data":{"reason":"head-moved","caseId":"m1","expected":"aaaaaaa111111111111111111111111111111111","head":"bbbbbbb222222222222222222222222222222222"}}""";

    private const string Busy = """{"exitCode":1,"message":"m1 was not recorded: another process is writing verify.json.","data":null}""";

    private const string NewHelp = "  verify record <case> <result> [--note \"...\"] [--by developer|verifier|session] [--commit <sha>]\n";
    private const string OldHelp = "  verify record <case> <result> [--note \"...\"] [--by developer|verifier|session]\n";

    private readonly FakeProcessRunner _runner = new();
    private readonly CheckRecorder _recorder;

    public CheckRecorderTests() => _recorder = new CheckRecorder(_runner);

    private void Cli(string help, int exitCode = 0, string answer = Recorded)
    {
        _runner.On(r => r.Arguments.Contains("--help"), FakeProcessRunner.Exited(0, help));
        _runner.On(r => r.Arguments.Contains("record"), FakeProcessRunner.Exited(exitCode, answer));
        _recorder.Use(Repo, Exe);
    }

    private IReadOnlyList<string> RecordArguments =>
        Assert.Single(_runner.Requests, r => r.Arguments.Contains("record") && !r.Arguments.Contains("--help")).Arguments;

    [Fact]
    [Trait("AC", "manual-check.record-command")]
    public async Task Pass_RunsVerifyRecordInTheWorktree_WithTheFullCommit()
    {
        Cli(NewHelp);

        var result = await _recorder.RecordAsync(Repo, Worktree, "m1", CheckVerdict.Pass, A, null);

        Assert.Equal(CheckRecordStatus.Recorded, result.Status);
        Assert.Equal(["verify", "record", "m1", "PASS", "--by", "developer", "--commit", A, "--json"], RecordArguments);
        var run = _runner.Requests.Last();
        Assert.Equal((Exe, Worktree), (run.FileName, run.WorkingDirectory));
    }

    [Fact]
    [Trait("AC", "manual-check.record-command")]
    public async Task Fail_AlsoPassesTheNote()
    {
        Cli(NewHelp);

        await _recorder.RecordAsync(Repo, Worktree, "m1", CheckVerdict.Fail, A, "The text is cut");

        Assert.Equal(["verify", "record", "m1", "FAIL"], RecordArguments.Take(4));
        Assert.Equal("The text is cut", RecordArguments[RecordArguments.ToList().IndexOf("--note") + 1]);
        Assert.Equal(A, RecordArguments[RecordArguments.ToList().IndexOf("--commit") + 1]);
    }

    [Fact]
    [Trait("AC", "manual-check.head-moved")]
    public async Task TheCliRefusesAnotherHead_GivesTheNewHead()
    {
        Cli(NewHelp, 4, Moved);

        var result = await _recorder.RecordAsync(Repo, Worktree, "m1", CheckVerdict.Pass, A, null);

        Assert.Equal((CheckRecordStatus.HeadMoved, B), (result.Status, result.Head));
    }

    [Fact]
    [Trait("AC", "manual-check.old-cli")]
    public async Task AnExeWithoutTheOption_IsNeverAskedToRecord()
    {
        Cli(OldHelp);

        Assert.False(await _recorder.IsSupportedAsync(Repo));
        var result = await _recorder.RecordAsync(Repo, Worktree, "m1", CheckVerdict.Pass, A, null);

        Assert.Equal(CheckRecordStatus.CliTooOld, result.Status);
        Assert.DoesNotContain(_runner.Requests, r => r.Arguments.Contains("record") && !r.Arguments.Contains("--help"));
    }

    [Fact]
    [Trait("AC", "manual-check.error-stays")]
    public async Task ARefusalOrATimeout_IsAFailureWithItsReason()
    {
        Cli(NewHelp, 1, Busy);
        var busy = await _recorder.RecordAsync(Repo, Worktree, "m1", CheckVerdict.Pass, A, null);
        Assert.Equal(CheckRecordStatus.Failed, busy.Status);
        Assert.Contains("another process is writing", busy.Message);

        var slow = new FakeProcessRunner();
        slow.On(r => r.Arguments.Contains("--help"), FakeProcessRunner.Exited(0, NewHelp));
        slow.On(_ => true, FakeProcessRunner.TimedOut);
        var recorder = new CheckRecorder(slow);
        recorder.Use(Repo, Exe);
        var late = await recorder.RecordAsync(Repo, Worktree, "m1", CheckVerdict.Pass, A, null);
        Assert.Equal(CheckRecordStatus.Failed, late.Status);
        Assert.False(string.IsNullOrWhiteSpace(late.Message));
    }
}
