using System.Windows.Controls;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The line of the program above the cards: its place, and where the focus goes when its buttons change.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class CheckProgramViewTests
{
    private static readonly ProgramLook Building = new(false, true, null, "Restoring\nBuilding App");
    private static readonly ProgramLook Open = new(true, true, null, "Building App");

    // 238 is a card beside an open chat in the smallest window (800), 420 without it.
    [Theory]
    [InlineData(238, AppLocale.TraditionalChinese)]
    [InlineData(420, AppLocale.TraditionalChinese)]
    [InlineData(420, AppLocale.English)]
    [InlineData(900, AppLocale.TraditionalChinese)]
    public void ProgramThatHasOpened_LeavesTheCardsWhereTheyAre(double width, AppLocale locale) => AppResources.Run(() =>
    {
        var h = new ChecksHarness("m1") { RunCommand = "run" }.Listed();
        var desk = new ManualCheckDesk(
            h.H.Hub, h.H.Details, h.Recorder, h.Handoffs, h.Evidence, h.Conversations, new RecordingFileOpener(), h.H.Folders, h.Clipboard,
            new Localizer(locale), h.H.Time, h.Programs);
        var program = desk.For(null, ChecksHarness.Id).Program;
        program.OpenCommand.Execute(null);
        var host = ManualCheckButtonRowsTests.Host(program, "CheckProgram", width);
        var silent = Height();
        Look(Building);
        var opening = Height();
        Look(Open);

        Assert.Equal(CheckProgramState.Running, program.State);
        Assert.Equal(opening, Height(), 0.5);
        if (width >= 420)
        {
            Assert.Equal(silent, opening, 0.5);
        }

        void Look(ProgramLook look)
        {
            h.Programs.Runs[0].Now = look;
            h.H.Time.Advance(TimeSpan.FromSeconds(2));
        }

        double Height()
        {
            ViewHost.Drain();
            host.UpdateLayout();
            return DetailLayout.Bounds(DetailLayout.Element(host, "ChecksProgram"), host).Height;
        }
    });

    [Fact]
    public void Focus_FollowsTheLine_ButStaysOnACard() => Run(
        (b, s) =>
        {
            s.EndTurn();
            b.Click("status-go");
            Look(b, Open);
            Assert.True(b["Check-box.paste"].IsKeyboardFocusWithin);

            b["ChecksProgramReopen"].Focus();
            Look(b, new ProgramLook(false, false, 0, string.Empty));
            Assert.Equal("正在開啟程式…", b.Text("ChecksProgramText"));
            Assert.True(b["ChecksProgramCancel"].IsKeyboardFocused);

            b.Programs.Runs[^1].Now = new ProgramLook(false, false, 2, "no such file");
            b.Pass(TimeSpan.FromSeconds(1));
            Assert.True(b["ChecksProgramRetry"].IsKeyboardFocused);
            Assert.Equal("no such file", b.Text("ChecksProgramLastLine"));

            b.Click("ChecksProgramOutputToggle");
            Assert.Equal("$ run\nno such file", ((TextBox)b["ChecksProgramOutput"]).Text);
        },
        new BenchWork(Id, "verify") { Cases = Cases, Verify = Verified(Cases), RunCommand = "run" });

    private static void Look(AppBench b, ProgramLook look)
    {
        if (look.HasWindow)
        {
            b.Programs.Runs[^1].Now = look;
            b.Pass(TimeSpan.FromSeconds(1));
            return;
        }

        b.Click("ChecksProgramReopen");
        b.Programs.Runs[^1].Now = look;
        b.Pass(TimeSpan.FromSeconds(1));
    }
}
