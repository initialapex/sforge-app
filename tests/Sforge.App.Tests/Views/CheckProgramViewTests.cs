using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The line of the program above the cards: its place, and where the focus goes when its buttons change.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class CheckProgramViewTests
{
    private static readonly ProgramLook Building = new(false, true, null, "Restoring\nBuilding App");
    private static readonly ProgramLook Open = new(true, true, null, "Building App");
    private static readonly ProgramLook InTray = Open with { HasWindow = false };

    // 391 is the line in the smallest window (800); from 238, a card beside an open chat, so that no wrap in between is missed.
    [Theory]
    [InlineData(AppLocale.TraditionalChinese)]
    [InlineData(AppLocale.English)]
    public void ProgramThatOpens_LeavesTheCardsWhereTheyAre_AtEveryWidth(AppLocale locale) => AppResources.Run(() =>
    {
        var moved = new List<string>();
        foreach (var width in Enumerable.Range(0, 60).Select(n => 238 + (n * 4)).Append(391).Append(900))
        {
            var (h, program, host) = Line(width, locale);
            List<double> heights = [Height(host)];
            Look(h, Building);
            heights.Add(Height(host));
            h.H.Time.Advance(TimeSpan.FromSeconds(100));
            heights.Add(Height(host));
            Look(h, Open);
            heights.Add(Height(host));
            Look(h, InTray);
            Assert.False(program.CanSwitch);
            heights.Add(Height(host));

            Assert.Equal(CheckProgramState.Running, program.State);
            if (heights.Max() - heights.Min() > 0.5)
            {
                moved.Add($"{width}: {string.Join(", ", heights)}");
            }
        }

        Assert.Empty(moved);
    });

    [Fact]
    public void InTheSmallestWindow_TheButtonsStandBesideTheText() => AppResources.Run(() =>
    {
        var (h, _, host) = Line(391, AppLocale.TraditionalChinese);
        Look(h, Building);
        Look(h, Open);

        Assert.Equal(64, Height(host), 1.0);
    });

    [Fact]
    public void LastLineOfAFailure_ShowsWhole_UpToABound() => AppResources.Run(() =>
    {
        // A compiler error with its path, as long as they get.
        Assert.False(IsCut(string.Join(' ', Enumerable.Repeat("CsvWriter.cs(48,31):", 14))));
        Assert.True(IsCut(string.Join(' ', Enumerable.Repeat("CsvWriter.cs(48,31):", 200)), out var height));
        Assert.True(height < 300, $"The line is {height} high.");
    });

    [Fact]
    public void OutputBox_FollowsTheEnd_AlsoInAnotherWidth() => AppResources.Run(() =>
    {
        var (h, program, host) = Line(600, AppLocale.TraditionalChinese);
        var output = string.Join('\n', Enumerable.Range(1, 60).Select(n => $"{n} OrderDesk.Core -> bin\\Release\\net10.0\\OrderDesk.Core.dll"));
        Look(h, new ProgramLook(false, true, null, output));
        program.ToggleOutputCommand.Execute(null);
        ViewHost.Drain();
        var box = (TextBox)DetailLayout.Element(host, "ChecksProgramOutput");
        box.ScrollToEnd();
        Resize(600);
        Assert.True(IsAtEnd(), "The box does not start at its end.");

        Resize(391);
        Assert.True(IsAtEnd(), "A narrower box has left the end.");

        Look(h, new ProgramLook(false, true, null, output + "\nmore\nand more"));
        Resize(391);
        Assert.True(IsAtEnd(), "The box does not follow a new line.");

        box.ScrollToVerticalOffset(40);
        Resize(391);
        Resize(500);
        Look(h, new ProgramLook(false, true, null, output + "\nmore\nand more\nand more"));
        Resize(500);
        Assert.False(IsAtEnd(), "The box left what the developer scrolled to.");

        bool IsAtEnd() => box.ExtentHeight > box.ViewportHeight && box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight - 1;

        void Resize(double width)
        {
            host.Measure(new Size(width, 2000));
            host.Arrange(new Rect(0, 0, width, 2000));
            host.UpdateLayout();
            ViewHost.Drain();
        }
    });

    // A box with the focus brings its caret into view, and the caret must not go to the start with each new line.
    [Fact]
    public void OutputBoxWithTheFocus_StaysWhereItIs() => Run(
        (b, s) =>
        {
            var lines = Enumerable.Range(1, 90).Select(n => $"{n} OrderDesk.Core.dll").ToList();
            s.EndTurn();
            b.Click("status-go");
            Write(60);
            b.Click("ChecksProgramOutputToggle");
            var box = (TextBox)b["ChecksProgramOutput"];
            box.Focus();
            Write(70);
            Assert.True(box.IsKeyboardFocused);
            Assert.True(IsAtEnd(), $"The box left its end for {box.VerticalOffset}.");

            box.Select(box.Text.IndexOf("40 Order", StringComparison.Ordinal), 8);
            box.ScrollToVerticalOffset(300);
            b.Pass(TimeSpan.Zero);
            var offset = box.VerticalOffset;
            Assert.False(IsAtEnd());
            Write(80);
            Assert.Equal(offset, box.VerticalOffset, 1.0);
            Assert.Equal("40 Order", box.SelectedText);

            box.ScrollToEnd();
            Write(90);
            Assert.True(IsAtEnd(), "The box does not follow again.");
            Assert.Equal(string.Join('\n', lines), box.Text);

            void Write(int count)
            {
                b.Programs.Runs[^1].Now = new ProgramLook(false, true, null, string.Join('\n', lines.Take(count)));
                b.Pass(TimeSpan.FromSeconds(1));
            }

            bool IsAtEnd() => box.ExtentHeight > box.ViewportHeight && box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight - 1;
        },
        new BenchWork(Id, "verify") { Cases = Cases, Verify = Verified(Cases), RunCommand = "run" });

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

    [Fact]
    public void WindowThatGoesToTheTray_TakesItsButton_AndTheFocusStaysOnTheLine() => Run(
        (b, s) =>
        {
            s.EndTurn();
            b.Click("status-go");
            Look(b, Open);
            b["ChecksProgramSwitch"].Focus();
            b.Programs.Runs[^1].Now = InTray;
            b.Pass(TimeSpan.FromSeconds(1));
            Assert.False(b.Shows("ChecksProgramSwitch"));
            Assert.True(b["ChecksProgramReopen"].IsKeyboardFocused);

            b.Click("ChecksProgramReopen");
            b.Pass(TimeSpan.FromSeconds(6));
            Assert.Equal("程式沒有視窗了", b.Text("ChecksProgramText"));
            Assert.False(b.Shows("ChecksProgramSwitch"));
            Assert.True(b["ChecksProgramEnd"].IsKeyboardFocused);
            Assert.True(b.Place("ChecksProgramCancel").Right <= b.Place("ChecksProgramEnd").Left);
            Assert.True(ManualCheckBehavior.GetArms(b["ChecksProgramEnd"]));

            b.Click("ChecksProgramEnd");
            b.Pass(TimeSpan.FromSeconds(1));
            Assert.Equal(1, b.Programs.Runs[0].Stopped);
            Assert.Equal(2, b.Programs.Started.Count);
        },
        new BenchWork(Id, "verify") { Cases = Cases, Verify = Verified(Cases), RunCommand = "run" });

    // The program opens while the developer looks at another window, or takes it from them.
    [Fact]
    public void Focus_IsOnTheLastButton_AfterTheProgramHasOpenedInFront() => Run(
        (b, s) =>
        {
            s.EndTurn();
            b.Click("status-go");
            b["ChecksProgramCancel"].Focus();
            var window = Window.GetWindow(b["ChecksProgram"])!;
            InFront(() =>
            {
                Look(b, Open);
                Assert.False(window.IsKeyboardFocusWithin);
            });

            window.Activate();
            ViewHost.Drain();
            Assert.Equal("ChecksProgramSwitch", ViewHost.Focused);

            var card = b["Check-box.paste"];
            card.Focus();
            InFront(() =>
            {
                b.Programs.Runs[^1].Now = new ProgramLook(false, false, 1, "crash");
                b.Pass(TimeSpan.FromSeconds(1));
                Assert.Equal("程式意外結束", b.Text("ChecksProgramText"));
            });
            window.Activate();
            ViewHost.Drain();
            Assert.Same(card, Keyboard.FocusedElement);
        },
        new BenchWork(Id, "verify") { Cases = Cases, Verify = Verified(Cases), RunCommand = "run" });

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(1280, 560)]
    [InlineData(800, 640)]
    public void Start_ShowsTheWholeLine_AndTheBeginningOfTheCard(double width, double height) => Run(
        (b, s) =>
        {
            s.EndTurn();
            b.Click("status-go");
            var window = Window.GetWindow(b["ChecksProgram"])!;
            (window.Width, window.Height) = (width, height);
            ViewHost.Drain();
            b.Click("status-go");
            AssertShown(b, "box.paste");

            b.Programs.Runs[^1].Now = new ProgramLook(false, false, 1, "error CS1002: ; expected [OrderDesk.csproj]");
            b.Pass(TimeSpan.FromSeconds(1));
            Assert.Equal("程式沒有開起來", b.Text("ChecksProgramText"));
            AssertShown(b, "box.paste");
        },
        new BenchWork(Id, "verify") { Cases = Cases, Verify = Verified(Cases), RunCommand = "run" });

    [Theory]
    [InlineData("run")]
    [InlineData(null)]
    public void Start_ShowsTheCardAtTheTop_WhenItIsFarDownOrThereIsNoLine(string? command)
    {
        (string Id, string Level)[] cases = [.. Enumerable.Range(1, 12).Select(n => ($"box.m{n}", "manual")), .. Cases];
        var judged = DetailHarness.Verify([.. cases.Select(c =>
            c.Id.StartsWith("box.m", StringComparison.Ordinal) && 8 >= int.Parse(c.Id[5..], System.Globalization.CultureInfo.InvariantCulture)
                ? DetailHarness.Result(c.Id, "PASS", c.Level, "developer") : DetailHarness.NoResult(c.Id, c.Level))]);
        Run(
            (b, s) =>
            {
                s.EndTurn();
                b.Click("status-go");
                var card = b["Check-box.m9"];
                Assert.True(card.IsKeyboardFocusWithin);
                Assert.Equal(24, DetailLayout.Bounds(card, PageOf(card)).Top, 1.0);
            },
            new BenchWork(Id, "verify") { Cases = cases, Verify = judged, RunCommand = command });
    }

    private static void AssertShown(AppBench b, string card)
    {
        var page = PageOf(b["ChecksProgram"]);
        var line = DetailLayout.Bounds(b["ChecksProgram"], page);
        var first = DetailLayout.Bounds(b["Check-" + card], page);
        Assert.True(line.Top >= 0 && line.Bottom <= page.ViewportHeight, $"The line {line} is not whole in {page.ViewportHeight}.");
        Assert.True(first.Top + 60 <= page.ViewportHeight, $"The card {first} does not begin in {page.ViewportHeight}.");
    }

    private static ScrollViewer PageOf(DependencyObject element)
    {
        while (element is not ScrollViewer { Name: "Scroller" })
        {
            element = VisualTreeHelper.GetParent(element);
        }

        return (ScrollViewer)element;
    }

    // Another window has the focus meanwhile.
    private static void InFront(Action act)
    {
        var box = new TextBox();
        using var other = new ViewHost(box, 100, 100);
        box.Focus();
        ViewHost.Drain();
        act();
    }

    private static (ChecksHarness Checks, CheckProgramViewModel Program, Grid Host) Line(double width, AppLocale locale)
    {
        var h = new ChecksHarness("m1") { RunCommand = "run" }.Listed();
        var desk = new ManualCheckDesk(
            h.H.Hub, h.H.Details, h.Recorder, h.Handoffs, h.Evidence, h.Conversations, new RecordingFileOpener(), h.H.Folders, h.Clipboard,
            new Localizer(locale), h.H.Time, h.Programs);
        var program = desk.For(null, ChecksHarness.Id).Program;
        program.OpenCommand.Execute(null);
        return (h, program, ManualCheckButtonRowsTests.Host(program, "CheckProgram", width));
    }

    private static void Look(ChecksHarness h, ProgramLook look)
    {
        h.Programs.Runs[0].Now = look;
        h.H.Time.Advance(TimeSpan.FromSeconds(2));
    }

    private static double Height(Grid host)
    {
        ViewHost.Drain();
        host.UpdateLayout();
        // What it wants, without its margin: the host is higher and stretches it.
        return DetailLayout.Element(host, "ChecksProgram").DesiredSize.Height - 12;
    }

    private static bool IsCut(string line) => IsCut(line, out _);

    private static bool IsCut(string line, out double height)
    {
        var (h, _, host) = Line(391, AppLocale.TraditionalChinese);
        Look(h, new ProgramLook(false, false, 1, line));
        height = Height(host);
        var text = (TextBlock)DetailLayout.Element(host, "ChecksProgramLastLine");
        var whole = new TextBlock
        {
            Text = line, FontFamily = text.FontFamily, FontSize = text.FontSize, TextWrapping = text.TextWrapping, LineHeight = text.LineHeight,
            LineStackingStrategy = text.LineStackingStrategy,
        };
        whole.Measure(new Size(text.ActualWidth, double.PositiveInfinity));
        return whole.DesiredSize.Height > text.ActualHeight + 0.5;
    }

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
