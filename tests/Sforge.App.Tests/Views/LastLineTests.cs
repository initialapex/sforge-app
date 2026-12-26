using System.Windows;
using System.Windows.Automation;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The agent's last finished sentence as one steady line (last-line-rules, last-line-text, last-line-display).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class LastLineTests
{
    private const string Line = "DetailLastLineButton";
    private static readonly Guid S = OneCardBench.S;

    // ---------- last-line.extract ----------

    private static ForgeHub Talk(params ChatEvent[] events)
    {
        var hub = new ForgeHub(null);
        hub.Apply(new RepositoryOpened(Repo, Now));
        hub.Apply(new WorkspacesListed([Ws("w1")], Now));
        hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        hub.Apply(new MessageSent(S, "go", Now));
        foreach (var e in events)
        {
            hub.Apply(new ChatEventReceived(e, Now));
        }

        return hub;
    }

    private static string? LastOf(ForgeHub hub) => LastLine.Of(hub.State.Transcripts[S])?.Text;

    private const string Mixed = "先看規格。\n\n接著改 **橫幅** 的 `Banner`。\n\n```csharp\nvar x = 1;\n```\n\n然後我要";

    [Fact]
    [Trait("AC", "last-line.extract")]
    public void TheLastFinishedSentence_IsNoCode_AndHasNoMarkdownMarks() =>
        Assert.Equal("接著改 橫幅 的 Banner。", LastOf(Talk(new TextDelta(S, Mixed))));

    [Fact]
    [Trait("AC", "last-line.extract")]
    public void ASentenceThatGetsItsMark_IsTheNewLine() =>
        Assert.Equal("然後我要跑測試。", LastOf(Talk(new TextDelta(S, Mixed), new TextDelta(S, "跑測試。"))));

    [Fact]
    [Trait("AC", "last-line.extract")]
    public void ASubagentsText_ChangesNothing() =>
        Assert.Equal("先看規格。", LastOf(Talk(new AssistantText(S, "先看規格。"), new AssistantText(S, "subagent 說的話。") { ParentToolUseId = "t1" })));

    [Fact]
    [Trait("AC", "last-line.extract")]
    public void ATextOfCodeOnly_KeepsTheLineBefore() =>
        Assert.Equal("先看規格。", LastOf(Talk(new AssistantText(S, "先看規格。"), new AssistantText(S, "```\nvar x = 1;\n```"))));

    // ---------- last-line.banner ----------

    private static void Run(Action<OneCardBench> test) => OneCardBench.Run(
        () => new OneCardBench(req: Req(steps: [Step("1", "doing")], next: "1")),
        b => b.Work(),
        test);

    [Fact]
    [Trait("AC", "last-line.banner")]
    public void WhileTheAgentWorks_TheBannerHasItsLastLineAndTime_AndNoStep() => Run(b =>
    {
        b.Say("正在改橫幅。");
        b.Pass(2);

        Assert.Contains("正在改橫幅。", b.Text(Line), StringComparison.Ordinal);
        Assert.Contains("剛剛", b.Text(Line), StringComparison.Ordinal);
        Assert.DoesNotContain("Step 1", b.Text("DetailBanner"), StringComparison.Ordinal);

        b.Pass(180);
        Assert.Contains("3 分鐘前", b.Text(Line), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "last-line.banner")]
    public void ThreeSentencesInASecond_ChangeTheLineOnceInTwoSeconds() => Run(b =>
    {
        b.Say("第零句。");
        b.Pass(0);
        Assert.Contains("第零句。", b.Text(Line), StringComparison.Ordinal);
        string[] sentences = ["第零句。", "第一句。", "第二句。", "第三句。"];
        var shown = new List<string>();
        void Look()
        {
            var text = sentences.Single(s => b.Text(Line).Contains(s, StringComparison.Ordinal));
            if (shown.Count == 0 || shown[^1] != text)
            {
                shown.Add(text);
            }
        }

        Look();
        foreach (var sentence in sentences[1..])
        {
            b.Pass(0.3);
            b.Say(sentence);
            Look();
        }

        for (var i = 0; i < 11; i++)
        {
            b.Pass(0.1);
            Look();
        }

        Assert.Equal(["第零句。", "第三句。"], shown);
    });

    [Fact]
    [Trait("AC", "last-line.banner")]
    public void WhenTheAgentWaits_TheLineGivesWayToTheReason() => Run(b =>
    {
        b.Say("正在改橫幅。");
        Assert.True(b.Shows(Line));

        b.Ask("q", Scope);

        Assert.False(b.Shows(Line));
        Assert.True(b.IsInCard("DetailQuestion-q"));
    });

    [Fact]
    [Trait("AC", "last-line.banner")]
    public void AfterTheDevelopersStop_TheLineStays() => Run(b =>
    {
        b.Say("正在改橫幅。");
        b.EndTurn(interrupted: true);

        Assert.Contains("正在改橫幅。", b.Text(Line), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "last-line.banner")]
    public void AnAgentThatStoppedByItself_HasOnlyItsLastText() => Run(b =>
    {
        b.Say("要用哪一個？");
        Assert.True(b.Shows(Line));

        b.EndTurn();

        Assert.Contains("要用哪一個？", b.Text("DetailPausedText"), StringComparison.Ordinal);
        Assert.False(b.Shows(Line));
    });

    [Fact]
    [Trait("AC", "last-line.banner")]
    public void TheRunningRows_OfTheListAndTheOverview_HaveTheLine() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        h.Open.Open(OneListHarness.Group);
        h.Open.Enter(OneListHarness.A);
        h.Hub.Apply(new RepositoryOpened(OneListHarness.A, OneListHarness.Now));
        h.Put(OneListHarness.A, new Shop("run"));
        var agent = h.Agent(OneListHarness.A, "run");
        h.Hub.Apply(new MessageSent(agent, "go", OneListHarness.Now));
        h.Hub.Apply(new ChatEventReceived(new AssistantText(agent, "正在改橫幅。"), OneListHarness.Now));

        using var list = new ViewHost(new WorkspacesView { DataContext = h.Workspaces });
        using var overview = new ViewHost(new OverviewView { DataContext = h.Overview });

        Assert.Contains("正在改橫幅。", OneCardBench.TextOf(list["WorkspaceLastLineButton-app-run"]), StringComparison.Ordinal);
        Assert.Contains("正在改橫幅。", OneCardBench.TextOf(overview["OverviewLastLineButton-app-run"]), StringComparison.Ordinal);
    });

    // ---------- last-line.open-chat ----------

    [Fact]
    [Trait("AC", "last-line.open-chat")]
    public void AClickOnTheLine_ExpandsTheChatOfThisWorkspace() => Run(b =>
    {
        b.Say("正在改橫幅。");
        b.Panel.IsExpanded = false;

        b.Click(Line);

        Assert.Equal((true, "w1"), (b.Panel.IsExpanded, b.Panel.WorkspaceId));
    });

    [Fact]
    [Trait("AC", "last-line.open-chat")]
    public void TheLine_IsNotAnnounced() => Run(b =>
    {
        b.Say("正在改橫幅。");

        Assert.All(OneCardBench.Shown(b[Line]).OfType<FrameworkElement>(), e => Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(e)));
    });
}
