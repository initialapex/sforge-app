using Sforge.App.Core.Checks;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>status-go opens the program to check, and the line above the cards follows it.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class OpenProgramTests
{
    private const string Command = "tools\\run.cmd";

    private static BenchWork Work(string? command = Command) => new(Id, "verify") { Cases = Cases, Verify = Verified(Cases), RunCommand = command };

    [Fact]
    [Trait("AC", "open-program.start-opens")]
    public void Start_OpensTheProgram_AndLeadsToTheFirstCard() => Run(
        (b, s) =>
        {
            s.EndTurn();
            Assert.Equal("開始驗收", b.Text("status-go"));

            b.Click("status-go");

            Assert.Equal(Command, Assert.Single(b.Programs.Started).Command);
            Assert.True(b["Check-box.paste"].IsKeyboardFocusWithin);
            Assert.True(b.Shows("ChecksProgram"));
            Assert.Equal("正在開啟程式…", b.Text("ChecksProgramText"));
        },
        Work());

    [Fact]
    [Trait("AC", "open-program.start-opens")]
    public void WhenOnlyTheLeadHasToHear_TheButtonOpensNothing() => Run(
        (b, s) =>
        {
            s.EndTurn();
            Assert.Equal("開始驗收", b.Text("status-go"));

            string[] manual = ["box.paste", "box.dark"];
            var judged = DetailHarness.Verify(
                [.. Cases.Select(c => DetailHarness.Result(c.Id, "PASS", c.Level, manual.Contains(c.Id) ? "developer" : "verifier"))]);
            s.Put(Work() with { Verify = judged });
            b.Hub.Apply(new CheckHandoffChanged(AppBench.A, Id, new CheckHandoff(judged.Head, AppBench.Now), AppBench.Now));
            ViewHost.Drain();
            Assert.Equal("前往驗收", b.Text("status-go"));

            b.Click("status-go");
            Assert.Empty(b.Programs.Started);
        },
        Work());

    [Fact]
    [Trait("AC", "open-program.start-again")]
    public void StartAgain_WhileTheProgramIsOpen_OnlyLeadsToTheCard() => Run(
        (b, s) =>
        {
            s.EndTurn();
            b.Click("status-go");
            b.Click("status-go");
            Assert.Single(b.Programs.Started);

            b.Programs.Runs[0].Now = new ProgramLook(true, true, null, string.Empty);
            b.Pass(TimeSpan.FromSeconds(2));
            Assert.Equal("程式已開啟", b.Text("ChecksProgramText"));
            b.Click("status-go");

            Assert.Single(b.Programs.Started);
            Assert.True(b["Check-box.paste"].IsKeyboardFocusWithin);
        },
        Work());

    [Fact]
    [Trait("AC", "open-program.setting")]
    public void OnlyWithARunCommand_IsThereALine() => Run(
        (b, s) =>
        {
            s.EndTurn();
            Assert.Equal("前往驗收", b.Text("status-go"));
            b.Click("status-go");
            Assert.True(b["Check-box.paste"].IsKeyboardFocusWithin);
            Assert.False(b.Shows("ChecksProgram"));
            Assert.Empty(b.Programs.Started);

            s.Put(Work());
            Assert.True(b.Shows("ChecksProgram"));
            Assert.Equal("開始驗收", b.Text("status-go"));
        },
        Work(command: null));

    [Fact]
    [Trait("AC", "open-program.phases")]
    public void WithoutManualCases_ThereIsNoLine() => Run(
        (b, s) =>
        {
            s.EndTurn();
            b.Click("status-go");
            Assert.True(b.Shows("ChecksProgram"));

            (string Id, string Level)[] cases = [("box.auto", "auto")];
            s.Put(Work() with { Cases = cases, Verify = Verified(cases) });
            Assert.False(b.Shows("ChecksProgram"));
        },
        Work());
}
