using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>A bubble says what its agent does once that is newer than the last thing it said (bubble-shows-action decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageActionTests
{
    private const string Said = "I look at the tests first.";

    private static StageFigureViewModel Figure(AppBench b, string id) => Assert.Single(b.Figures, f => f.Id == id);

    private static void Call(StageScene s, string? agent, string id, string tool, object input) =>
        s.Hear(new ToolCalled(s.Session, id, tool, AgentTalk.Json(input)) { ParentToolUseId = agent });

    private static void PassSeconds(AppBench b, double seconds) => b.Pass(TimeSpan.FromSeconds(seconds));

    // The agents whose last words can be seen above them.
    private static string[] Speaking(AppBench b) =>
        [.. b.Figures.Where(f => f.Speech is { } speech && b.Text("agent-" + f.Id).Contains(speech, StringComparison.Ordinal)).Select(f => f.Id)];

    [Fact]
    [Trait("AC", "bubble-action.replaces-old-text")]
    public void AToolAfterAText_TakesItsPlace_UntilTheAgentSpeaksAgain() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Say("a", Said);
        Assert.Equal(Said, Figure(b, "a").Speech);

        s.Tool("a", "t1", "git diff --stat");
        PassSeconds(b, 4);
        Assert.Equal("正在執行 git diff --stat", Figure(b, "a").Speech);
        Assert.Contains("正在執行 git diff --stat", b.Text("agent-a"), StringComparison.Ordinal);
        Assert.DoesNotContain(Said, b.Text("agent-a"), StringComparison.Ordinal);

        s.Result("a", "t1", "1 file changed");
        Assert.Equal("正在執行 git diff --stat", Figure(b, "a").Speech);

        s.Say("a", "Two tests fail.");
        Assert.Equal("Two tests fail.", Figure(b, "a").Speech);
        Assert.Contains("Two tests fail.", b.Text("agent-a"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "bubble-action.lead-and-others")]
    public void TheLeadAndARole_SayWhatTheyDo() => Run(
        (b, s) =>
        {
            s.Say(null, "I begin.");
            s.Tool(null, "t1", "dotnet build");
            PassSeconds(b, 4);

            Assert.Equal("正在執行 dotnet build", Figure(b, "lead").Speech);
            Assert.Equal("正在修改 mockup-v5.html", Figure(b, Ui).Speech);
        },
        new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Running)] },
        before: b => b.Hub.Apply(new TranscriptRead(
            Ui,
            new TranscriptPart(
                [
                    Wrote(new UserText(Guid.Parse(Ui), "mockup v5")),
                    Wrote(new AssistantText(Guid.Parse(Ui), "The buttons wrap.")),
                    Wrote(new ToolCalled(Guid.Parse(Ui), "u1", "Edit", AgentTalk.Json(new { file_path = @"C:\Work\calc\mockup-v5.html" }))),
                ],
                true,
                false),
            AppBench.Now)));

    public static TheoryData<string, object, string, string> Words => new()
    {
        { "Edit", new { file_path = @"C:\Work\calc\src\StageBuilder.cs" }, "正在修改 StageBuilder.cs", "Editing StageBuilder.cs" },
        { "Write", new { file_path = "C:/Work/calc/README.md" }, "正在修改 README.md", "Editing README.md" },
        { "NotebookEdit", new { notebook_path = @"C:\Work\calc\plot.ipynb" }, "正在修改 plot.ipynb", "Editing plot.ipynb" },
        { "Read", new { file_path = @"C:\Work\calc\src\StageBuilder.cs" }, "正在讀取 StageBuilder.cs", "Reading StageBuilder.cs" },
        { "Bash", new { command = "git status\ngit diff" }, "正在執行 git status", "Running git status" },
        { "PowerShell", new { command = "Get-ChildItem" }, "正在執行 Get-ChildItem", "Running Get-ChildItem" },
        { "Grep", new { pattern = "LastText" }, "正在搜尋 LastText", "Searching for LastText" },
        { "Glob", new { pattern = "**/*.xaml" }, "正在搜尋 **/*.xaml", "Searching for **/*.xaml" },
        { "WebFetch", new { url = "https://example.com/docs" }, "正在讀取網頁 https://example.com/docs", "Reading the page https://example.com/docs" },
        { "Task", new { description = "核心訊息" }, "正在交辦 核心訊息", "Handing over 核心訊息" },
        { "Agent", new { description = "核心訊息" }, "正在交辦 核心訊息", "Handing over 核心訊息" },
        { "WebSearch", new { query = "wpf" }, "正在使用 WebSearch", "Using WebSearch" },
        { "Read", new { }, "正在使用 Read", "Using Read" },
    };

    [Theory]
    [MemberData(nameof(Words), DisableDiscoveryEnumeration = true)]
    [Trait("AC", "bubble-action.words")]
    public void EveryTool_HasItsWords_InBothLanguages(string tool, object input, string chinese, string english) => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Say("a", Said);

        // One that hands work over in the background goes on working itself.
        Call(s, "a", "t1", tool, input);
        if (tool is "Task" or "Agent")
        {
            s.Hear(new ToolResult(s.Session, "t1", "Launched.", false) { ParentToolUseId = "a", Background = true });
        }

        PassSeconds(b, 4);
        Assert.Equal(chinese, Figure(b, "a").Speech);

        var state = b.Hub.State;
        var stage = new StageBuilder(new Localizer(AppLocale.English), b.Time, state, state.Workspaces[0], true, TimeSpan.FromMinutes(10), new HashSet<string>()).Build();
        Assert.Equal(english, Assert.Single(stage.Figures, f => f.Id == "a").Speech);
    });

    [Fact]
    [Trait("AC", "bubble-action.hold")]
    public void AnAction_StaysTwoSeconds_ThenTheNewestShows_ButATextShowsAtOnce() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Say("a", Said);
        PassSeconds(b, 4);
        s.Tool("a", "t1", "first");
        PassSeconds(b, .5);
        s.Tool("a", "t2", "second");
        Assert.Equal("正在執行 first", Figure(b, "a").Speech);
        PassSeconds(b, .5);
        s.Tool("a", "t3", "third");
        PassSeconds(b, .9);
        Assert.Equal("正在執行 first", Figure(b, "a").Speech);

        PassSeconds(b, .1);
        Assert.Equal("正在執行 third", Figure(b, "a").Speech);
        Assert.Contains("正在執行 third", b.Text("agent-a"), StringComparison.Ordinal);

        s.Say("a", "All pass.");
        Assert.Equal("All pass.", Figure(b, "a").Speech);
    });

    [Fact]
    [Trait("AC", "bubble-action.hold")]
    public void AnActionThatStoodLongEnough_GivesWayAtOnce() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Tool("a", "t1", "first");
        PassSeconds(b, 5);
        s.Tool("a", "t2", "second");

        Assert.Equal("正在執行 second", Figure(b, "a").Speech);
    });

    [Fact]
    [Trait("AC", "bubble-action.other-states")]
    public void OneThatAsks_OrIsQuiet_OrWaitsForItsAgents_SaysWhatItSaidBefore() => Run((b, s) =>
    {
        s.Say(null, "I hand it over.");
        s.Tool(null, "t0", "git status");
        s.Result(null, "t0", "clean");
        PassSeconds(b, 4);
        Assert.Equal("正在執行 git status", Figure(b, "lead").Speech);

        s.Start("a", "implementer", "one", background: false);
        Assert.Equal("I hand it over.", Figure(b, "lead").Speech);

        s.Say("a", Said);
        s.Tool("a", "t1", "dotnet test");
        PassSeconds(b, 4);
        Assert.Equal("正在執行 dotnet test", Figure(b, "a").Speech);

        s.AskPermission("a");
        Assert.Equal((Said, "◆ 等你允許"), (Figure(b, "a").Speech, Figure(b, "a").Chip));

        s.Resolve("p");
        s.Pass(12);
        Assert.Equal("12 分鐘沒有新動作", Figure(b, "a").Speech);
    });

    [Fact]
    [Trait("AC", "bubble-action.bubble-stays")]
    public void WhereOnlyOneBubbleFits_AnActionDoesNotTakeIt_ButATextDoes() => Run((b, s) =>
    {
        string[] agents = ["a", "b", "c", "d", "e", "f"];
        foreach (var id in agents)
        {
            s.Start(id, "implementer", id);
            s.Say(id, "Here is " + id + ".");
        }

        for (var width = 1280; Speaking(b).Length > 1 && width >= 900; width -= 20)
        {
            b.Resize(width);
        }

        Assert.Equal(["f"], Speaking(b));

        s.Tool("b", "t1", "dotnet test");
        PassSeconds(b, 4);
        Assert.Equal("正在執行 dotnet test", Figure(b, "b").Speech);
        Assert.Equal(["f"], Speaking(b));

        s.Say("c", "Now I speak.");
        Assert.Equal(["c"], Speaking(b));
    });

    [Fact]
    [Trait("AC", "bubble-action.spoken")]
    public void AScreenReader_HearsTheAction_NotThatTheAgentSaidIt() => Run((b, s) =>
    {
        s.Start("a", "implementer", "共用訊息框");
        s.Say("a", Said);
        s.Tool("a", "t1", "git diff --stat");
        PassSeconds(b, 4);

        Assert.Equal("implementer，共用訊息框，執行中，正在執行 git diff --stat，看對話", b.NameOf("agent-a"));
    });
}
