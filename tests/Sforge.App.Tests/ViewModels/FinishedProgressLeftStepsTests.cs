using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// Progress of a merged or released workshop whose archive keeps the steps left after the PR, as every real archive
/// does (17 close is never checked): the done steps fold into one line that counts them, the steps left stay listed
/// as plain todo lines, and no step is marked current.
/// </summary>
public sealed class FinishedProgressLeftStepsTests
{
    private static readonly TimeSpan Plus8 = TimeSpan.FromHours(8);

    private readonly DetailHarness _h = new();
    private readonly FakeArchiveReader _archive = new();

    public FinishedProgressLeftStepsTests() => _h.List();

    private static ArchivedTask Task(string id, string status) => new(
        id,
        "Title " + id,
        "feat",
        status,
        new DateTimeOffset(2026, 12, 17, 13, 3, 0, Plus8),
        new DateTimeOffset(2026, 12, 17, 13, 53, 0, Plus8),
        null,
        null,
        "feat/" + id);

    // Steps 1-16 done with 16.1-16.7 under 16 (16.7 todo), 17 todo: the shape of a real merged archive.
    private static IReadOnlyList<StepView> RealArchiveSteps()
    {
        var steps = new List<StepView>();
        for (var k = 1; k <= 16; k++)
        {
            steps.Add(DetailHarness.Step(k.ToString(System.Globalization.CultureInfo.InvariantCulture), "done"));
        }

        for (var k = 1; k <= 7; k++)
        {
            steps.Add(DetailHarness.Step("16." + k.ToString(System.Globalization.CultureInfo.InvariantCulture), k == 7 ? "todo" : "done"));
        }

        steps.Add(DetailHarness.Step("17", "todo"));
        return steps;
    }

    private static ReqView Req(IReadOnlyList<StepView> steps) =>
        DetailHarness.Req(steps: steps, next: steps.FirstOrDefault(s => s.Status is "todo" or "doing")?.Id) with
        {
            Frontmatter = new Dictionary<string, string> { ["phase"] = "pr" },
        };

    private async Task<WorkspaceDetailViewModel> OpenAsync(ArchivedTask task, ReqView req, AppLocale locale = AppLocale.TraditionalChinese)
    {
        _archive.Details[task.Id] = new ArchivedTaskDetail(task, req, null);
        var page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(locale), _h.Time,
            new FakeChatPanel(), null, null, null, _h.Motion, _archive, new RecordingFileOpener(), new FakeLinkOpener());
        await page.OpenFinishedAsync(task.Id);
        return page;
    }

    [Theory]
    [InlineData("merged")]
    [InlineData("released")]
    [Trait("AC", "finished.detail")]
    public async Task MergedWithTheCloseStepLeft_FoldsTheDoneSteps_AndListsTheStepLeftAsTodo(string status)
    {
        var page = await OpenAsync(Task("20261217-done", status), Req(RealArchiveSteps()));

        Assert.Equal("16 步已完成", page.ProgressFoldText);
        var left = Assert.Single(page.Progress);
        Assert.Equal("17", left.Id);
        Assert.Equal(StepMark.Todo, left.Mark);
        Assert.False(left.IsCurrent);
        Assert.Null(left.StateText);
        Assert.Null(page.ProgressTodoText);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task Expanded_ShowsEveryTopLevelStep_WithNoneCurrent()
    {
        var page = await OpenAsync(Task("20261217-done", "merged"), Req(RealArchiveSteps()));

        page.ToggleProgressFoldCommand.Execute(null);
        Assert.Equal(17, page.Progress.Count);
        Assert.Equal("收起較早的步驟", page.ProgressFoldText);
        Assert.DoesNotContain(page.Progress, p => p.IsCurrent || p.Mark == StepMark.Current || p.StateText is not null);
        Assert.All(page.Progress.Take(16), p => Assert.Equal(StepMark.Done, p.Mark));
        Assert.Equal(StepMark.Todo, page.Progress[16].Mark);

        page.ToggleProgressFoldCommand.Execute(null);
        Assert.Equal("16 步已完成", page.ProgressFoldText);
        Assert.Equal(["17"], page.Progress.Select(p => p.Id));
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task DoingAndNotApplicableSteps_ADoingStepIsListedAsTodo_AnNaStepFoldsWithTheDoneOnes()
    {
        IReadOnlyList<StepView> steps =
        [
            DetailHarness.Step("1", "done"),
            DetailHarness.Step("2", "na"),
            DetailHarness.Step("3", "done"),
            DetailHarness.Step("4", "doing"),
            DetailHarness.Step("5", "todo"),
        ];

        var page = await OpenAsync(Task("20261217-done", "merged"), Req(steps));

        Assert.Equal("3 步已完成", page.ProgressFoldText);
        Assert.Equal(["4", "5"], page.Progress.Select(p => p.Id));
        Assert.All(page.Progress, p =>
        {
            Assert.Equal(StepMark.Todo, p.Mark);
            Assert.False(p.IsCurrent);
        });
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task English_CountsTheDoneSteps()
    {
        var page = await OpenAsync(Task("20261217-done", "merged"), Req(RealArchiveSteps()), AppLocale.English);

        Assert.Equal("16 steps done", page.ProgressFoldText);
    }
}
