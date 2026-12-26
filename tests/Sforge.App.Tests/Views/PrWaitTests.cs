using System.Windows.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.Views;

/// <summary>A PR or MR that is open and not merged yet, with its card and without one (pr-wait-counts, pr-link-source, merged-button).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class PrWaitTests
{
    private const string PrUrl = "https://github.com/o/r/pull/62";
    private const string MrUrl = "https://gitlab.example.com/g/p/-/merge_requests/17";
    private const string First = "DetailQuestionOption-r-0-0";
    private const string Merged = "DetailMergedButton";
    private const string Waits = "PR #62 已開好，還沒合併";
    private static readonly Guid S = OneCardBench.S;

    private static PermissionAsked Pr(Guid session, string id = "r") => Card(session, id, "PR", $"PR is open: {PrUrl}. Merged?", "已合併，結案", "要再改");

    private static void Run(Action<OneCardBench> test) => OneCardBench.Run(() => new OneCardBench("pr", req: Req() with { Frontmatter = new Dictionary<string, string> { ["base"] = "develop" } }), b => b.Work(), test);

    // The developer picked 要再改 on the PR card; the turn goes on.
    private static void AnswerThePrCard(OneCardBench b)
    {
        b.Ask(Pr(S));
        b.Agents.AnswerPermission("r", PermissionAnswer.AllowOnce with { Answers = new Dictionary<string, string> { [$"PR is open: {PrUrl}. Merged?"] = "要再改" } });
        ViewHost.Drain();
    }

    // ---------- pr-wait.card ----------

    [Theory]
    [Trait("AC", "pr-wait.card")]
    [InlineData("PR", PrUrl, "PR #62 已開好，還沒合併")]
    [InlineData("MR", MrUrl, "MR !17 已開好，還沒合併")]
    public void TheCard_SaysThePrIsOpen_AndOpensItWithoutAnAnswer(string header, string url, string title) => Run(b =>
    {
        b.Ask(Card(S, "r", header, $"It is open: {url}. Merged?", "已合併，結案", "要再改"));

        Assert.Equal(title, b.Text("DetailWaitCardTitleText"));
        b.Click("DetailQuestionOpenPrButton-r");
        Assert.Equal([url], b.Links.Opened);
        Assert.Empty(b.Agents.Answers);

        var all = b.AllText();
        Assert.DoesNotContain("檢查通過", all, StringComparison.Ordinal);
        Assert.DoesNotContain("可以合併", all, StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "pr-wait.card")]
    public void AnOption_CountsDownFiveSeconds_AndCanBeUndone() => Run(b =>
    {
        b.Ask(Pr(S));

        b.Click(First);
        Assert.True(b.IsInCard("DetailQuestionCountdown-r"));
        b.Click("DetailQuestionUndo-r");
        b.Pass(6);
        Assert.Empty(b.Agents.Answers);

        b.Click(First);
        b.Pass(4);
        Assert.Empty(b.Agents.Answers);
        b.Pass(1.5);
        Assert.Single(b.Agents.Answers);
    });

    [Fact]
    [Trait("AC", "pr-wait.card")]
    public void AMerge_IsSentOnlyAfterItsConfirmation() => Run(b =>
    {
        b.Ask(Card(S, "r", "Merge", "Merge it now?", "合併", "先不要"));
        Assert.True(b.IsInCard(First));

        b[First].Focus();
        ViewHost.Press(Key.Enter);
        b.Pass(6);
        Assert.True(b.IsInCard("DetailQuestionConfirmPanel-r"));
        Assert.Empty(b.Agents.Answers);

        b.Click("DetailQuestionConfirmBack-r");
        Assert.False(b.Shows("DetailQuestionConfirmPanel-r"));
        Assert.Equal(First, ViewHost.Focused);

        b.Click(First);
        b.Click("DetailQuestionConfirm-r");
        Assert.Equal("合併", Assert.Single(b.Agents.Answers).Answer.Answers!["Merge it now?"]);
    });

    [Fact]
    [Trait("AC", "pr-wait.card")]
    public void WhenTheAppSeesTheMerge_ItAnswers_AndTheReceiptSaysSo() => Run(b =>
    {
        using var answerer = new MergeAnswerer(b.Hub, b.Agents, run => run());
        b.Ask(Pr(S));
        Assert.True(b.IsInCard("DetailQuestion-r"));

        b.Hub.Apply(new MergesChecked(["w1"], b.Time));
        ViewHost.Drain();

        Assert.True(Assert.Single(b.Agents.Answers).Answer.ByApp);
        Assert.False(b.Shows("DetailWaitCard"));
        Assert.Contains("app 已替你回答 PR 卡", b.Text("DetailQuestionAnswered-r"), StringComparison.Ordinal);
    });

    // ---------- pr-wait.no-card ----------

    [Fact]
    [Trait("AC", "pr-wait.no-card")]
    public void AnIdleAgent_LeavesThePrToTheDeveloper_WithItsTwoButtons() => Run(b =>
    {
        AnswerThePrCard(b);
        b.EndTurn();

        Assert.Contains(Waits, b.Text("NowText"), StringComparison.Ordinal);
        Assert.Contains("等你", b.Text("DetailState"), StringComparison.Ordinal);
        Assert.Contains("PR #62", b.Text("DetailOpenPr"), StringComparison.Ordinal);
        b.Click("DetailOpenPr");
        Assert.Equal([PrUrl], b.Links.Opened);

        Assert.Equal("已合併，請 lead 收尾", b.Text(Merged));
        b.Click(Merged);
        var (workspace, text) = Assert.Single(b.Conversations.Sent);
        Assert.Equal("w1", workspace);
        Assert.Contains("合併", text, StringComparison.Ordinal);
        Assert.Contains("收尾", text, StringComparison.Ordinal);
        Assert.False(b.Shows("DetailCloseText"));
    });

    [Fact]
    [Trait("AC", "pr-wait.no-card")]
    public void TheListAndTheOverview_CountItAsWaiting() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        h.Open.Open(OneListHarness.Group);
        h.Open.Enter(OneListHarness.A);
        h.Hub.Apply(new RepositoryOpened(OneListHarness.A, OneListHarness.Now));
        h.Put(OneListHarness.A, new Shop("ship", "pr"));
        var agent = h.Agent(OneListHarness.A, "ship");
        h.Hub.Apply(new MessageSent(agent, "go", OneListHarness.Now));
        h.Hub.Apply(new PermissionRequested(Pr(agent), OneListHarness.Now));
        h.Hub.Apply(new PermissionResolved("r", OneListHarness.Now) { Answer = PermissionAnswer.AllowOnce });
        h.EndTurn(agent);

        Assert.True(h.Overview.Workspaces.Single(w => w.AutomationId == "OverviewWorkspace-app-ship").IsWaiting);
        using var list = new ViewHost(new WorkspacesView { DataContext = h.Workspaces });
        using var overview = new ViewHost(new OverviewView { DataContext = h.Overview });
        Assert.Contains(Waits, OneCardBench.TextOf(list["WorkspaceReason-app-ship"]), StringComparison.Ordinal);
        Assert.Contains(Waits, OneCardBench.TextOf(overview["OverviewWorkspaceReason-app-ship"]), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "pr-wait.no-card")]
    public void AfterARestartOfTheApp_TheLinkIsStillThere_AndTheButtonStartsTheLead() => OneCardBench.Run(
        () => new OneCardBench("pr", hasAgent: false),
        b => b.Hub.Apply(new SessionRestored(
            S,
            "w1",
            "w1-lead",
            [
                new AgentSessionOpened(S, "w1", "w1-lead", Now),
                new MessageSent(S, "go", Now),
                new PermissionRequested(Pr(S), Now),
                new PermissionResolved("r", Now) { Answer = PermissionAnswer.AllowOnce },
                new ChatEventReceived(new Core.Chat.AssistantText(S, "好。"), Now),
                new ChatEventReceived(new Core.Chat.TurnCompleted(S, "success", false, "ok", 0.1m, 0.1m), Now),
            ],
            Now)),
        b =>
        {
            Assert.Contains(Waits, b.Text("NowText"), StringComparison.Ordinal);
            Assert.Equal("已合併，啟動 lead 收尾", b.Text(Merged));
            b.Click("DetailOpenPr");
            Assert.Equal([PrUrl], b.Links.Opened);
        });

    [Fact]
    [Trait("AC", "pr-wait.no-card")]
    public void AnAgentThatAsksInText_KeepsItsTextAndTheReplyBox_UnderThePr() => Run(b =>
    {
        AnswerThePrCard(b);
        b.Say("要改什麼？");
        b.EndTurn();

        Assert.Contains(Waits, b.Text("NowText"), StringComparison.Ordinal);
        Assert.Contains("要改什麼？", b.Text("DetailPausedText"), StringComparison.Ordinal);
        Assert.False(b.Shows("DetailLastLineButton"));

        ((System.Windows.Controls.TextBox)b["DetailPausedReply"]).Text = "改標題";
        ViewHost.Drain();
        b.Click("DetailPausedSend");
        Assert.Equal(("w1", "改標題"), Assert.Single(b.Conversations.Sent));
    });

    [Fact]
    [Trait("AC", "pr-wait.no-card")]
    public void WhileTheAgentChangesThePr_TheBannerIsRunning_AndStillOpensIt() => Run(b =>
    {
        AnswerThePrCard(b);

        Assert.Contains("執行中", b.Text("DetailState"), StringComparison.Ordinal);
        Assert.False(b.Shows(Merged));
        b.Click("DetailOpenPr");
        Assert.Equal([PrUrl], b.Links.Opened);
    });

    [Fact]
    [Trait("AC", "pr-wait.no-card")]
    public void WithoutAPrCard_TheAgentOnlyStopped() => Run(b =>
    {
        b.Say("好了。");
        b.EndTurn();

        Assert.Contains("停在 PR 階段，app 還沒看到合併", b.Text("DetailBanner"), StringComparison.Ordinal);
        Assert.False(b.Shows("DetailOpenPr"));
        Assert.False(b.Shows(Merged));
        Assert.Equal(AttentionRule.Paused, WorkspaceAttention.Of(b.Hub.State, b.Hub.State.Workspaces[0], null).Rule);
    });
}
