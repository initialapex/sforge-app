using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>What the developer can do about an agent that has been quiet for long (quiet-agent).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class QuietPanelTests
{
    private static void HasButtons(AppBench b, params string[] ids) =>
        Assert.Equal(ids, ((string[])["show", "lead", "stop"]).Where(id => b.Shows("agent-actions-" + id)));

    private static string OneLine(AppBench b, string id) => string.Concat(b.Text(id).Split('\n'));

    // The transcript of a listed session, whose last action was at the start of the test.
    private static void Began(AppBench b, string id, string task) => b.Hub.Apply(
        new TranscriptRead(id, new TranscriptPart([Wrote(new UserText(Guid.Parse(id), task))], true, false), AppBench.Now));

    // ---------- quiet.panel ----------

    [Fact]
    [Trait("AC", "quiet.panel")]
    public void AQuietAgent_OpensThePanel_AndAWorkingOneItsConversation() => Run(
        (b, s) =>
        {
            s.Start("a", "implementer", "匯出設定");
            s.Start("w", "implementer", "共用訊息框");
            s.Say("w", "It works.");
            b.Click("agent-w");
            b.WaitForRightChat("It works.");
            Assert.False(b.Shows("agent-actions"));
            b.Click("agent-back");

            s.Pass(9);
            s.Say("w", "Still here.");
            s.Pass(3);
            b.Click("agent-a");
            HasButtons(b, "show", "lead", "stop");
            Assert.Equal(("看對話", "請 lead 處理", "停止…"), (b.Text("agent-actions-show"), b.Text("agent-actions-lead"), b.Text("agent-actions-stop")));
            Assert.Contains("implementer", b.Text("agent-actions"), StringComparison.Ordinal);
            Assert.Contains("匯出設定", b.Text("agent-actions"), StringComparison.Ordinal);
            Assert.Contains("12 分鐘沒有新動作。它可能還在想，也可能不會再動。", OneLine(b, "agent-actions"), StringComparison.Ordinal);

            b.Click("agent-actions-show");
            b.WaitForRightChat("Please do: 匯出設定");
            Assert.False(b.Shows("agent-actions"));
        },
        hasClaude: true);

    [Fact]
    [Trait("AC", "quiet.panel")]
    public void ATerminalsLead_CannotBeStoppedHere_AndARoleCan() => Run(
        (b, s) =>
        {
            s.Pass(12);

            b.Click("agent-" + Term);
            HasButtons(b, "show");
            Assert.Contains("要停止，請回到那個終端機。", OneLine(b, "agent-actions"), StringComparison.Ordinal);
            b.Shortcut(System.Windows.Input.Key.Escape);
            Assert.False(b.Shows("agent-actions"));

            b.Click("agent-" + Ui);
            HasButtons(b, "show", "lead", "stop");
        },
        new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Running), Listed(Term, "lead", AgentActivity.Running)] },
        hasClaude: true,
        before: b =>
        {
            Began(b, Ui, "mockup v5");
            Began(b, Term, "更新操作手冊");
        });

    [Fact]
    [Trait("AC", "quiet.panel")]
    public void TheLeadIsAsked_WithOneSentence_AtOnce() => Run(
        (b, s) =>
        {
            s.Start("a", "implementer", "匯出設定");
            s.Pass(12);
            b.Click("agent-a");

            b.Click("agent-actions-lead");

            AppBench.Until(() => b.Claudes[0].Sent.Count == 2, "The message to the lead");
            Assert.Equal("implementer「匯出設定」12 分鐘沒有新動作，請看一下它的狀況，需要時停掉重做。", b.Claudes[0].Sent[1]);
            Assert.False(b.Shows("agent-actions"));
        },
        hasClaude: true);

    // ---------- quiet.stop-subagent ----------

    [Theory]
    [Trait("AC", "quiet.stop-subagent")]
    [InlineData("OUTER")]
    [InlineData("INNER")]
    public void AStop_IsConfirmed_AndStopsThatAgentOnly(string id) => Run(
        (b, s) =>
        {
            s.Start("OUTER", "general-purpose", "outer work", background: false);
            s.Start("INNER", "Explore", "inner work", parent: "OUTER", background: false);
            s.Pass(12);
            b.Click("agent-" + id);
            b.Click("agent-actions-stop");

            Assert.Equal("agent-stop-no", AppBench.Focused);
            var text = OneLine(b, "agent-actions");
            Assert.Contains(id == "INNER" ? "要停止 Explore「inner work」嗎？" : "要停止 general-purpose「outer work」嗎？", text, StringComparison.Ordinal);
            Assert.Contains("做到一半的檔案會留著。其他工作照跑，", text, StringComparison.Ordinal);
            Assert.Contains("開它的 agent 會知道是你停的", text, StringComparison.Ordinal);
            Assert.Empty(b.Claudes[0].StoppedTasks);

            b.Click("agent-stop-yes");
            AppBench.Until(() => !b.Shows("agent-actions"), "The end of the panel");
            Assert.Equal(["task-" + id], b.Claudes[0].StoppedTasks);

            s.End(id, "stopped");
            b.Click("status-agents");
            Assert.Contains("你停止了", b.Text("agent-" + id), StringComparison.Ordinal);
            Assert.DoesNotContain("你停止了", b.Text(id == "INNER" ? "agent-OUTER" : "agent-INNER"), StringComparison.Ordinal);
        },
        hasClaude: true);

    [Fact]
    [Trait("AC", "quiet.stop-subagent")]
    public void Cancel_StopsNothing() => Run(
        (b, s) =>
        {
            s.Start("a", "implementer", "匯出設定");
            s.Pass(12);
            b.Click("agent-a");
            b.Click("agent-actions-stop");

            b.Click("agent-stop-no");

            Assert.False(b.Shows("agent-actions"));
            Assert.Empty(b.Claudes[0].StoppedTasks);
        },
        hasClaude: true);

    [Fact]
    [Trait("AC", "quiet.stop-subagent")]
    public void WhenClaudeRefuses_ThePanelSaysWhy_AndTheAgentIsStillThere() => Run(
        (b, s) =>
        {
            s.Start("a", "implementer", "匯出設定");
            s.Pass(12);
            b.Claudes[0].StopTaskError = "No task found with ID";
            b.Click("agent-a");
            b.Click("agent-actions-stop");

            b.Click("agent-stop-yes");

            AppBench.Until(() => b.Text("agent-actions").Contains("No task found with ID", StringComparison.Ordinal), "The reason");
            Assert.True(b.Shows("agent-a"));
        },
        hasClaude: true);

    // ---------- quiet.stop-role ----------

    [Fact]
    [Trait("AC", "quiet.stop-role")]
    public void ARoleIsStopped_AndTheAppsLeadHearsIt() => Run(
        (b, s) =>
        {
            s.Pass(12);
            b.Click("agent-" + Ui);
            b.Click("agent-actions-stop");
            Assert.Contains("lead", OneLine(b, "agent-actions"), StringComparison.Ordinal);
            Assert.DoesNotContain("終端機", OneLine(b, "agent-actions"), StringComparison.Ordinal);

            b.Click("agent-stop-yes");

            AppBench.Until(() => b.Claudes[0].Sent.Count == 2, "The message to the lead");
            Assert.Equal([Ui], b.Roles.Stopped);
            Assert.Contains("ui-ux", b.Claudes[0].Sent[1], StringComparison.Ordinal);
            Assert.False(b.Shows("agent-" + Ui));
        },
        new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Running)] },
        hasClaude: true,
        before: b => Began(b, Ui, "mockup v5"));

    [Fact]
    [Trait("AC", "quiet.stop-role")]
    public void WithTheLeadInATerminal_TheDeveloperIsAskedToTellIt() => AppBench.Alone(
        b =>
        {
            b.Put(AppBench.A, new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Running), Listed(Term, "lead", AgentActivity.Running)] });
            Began(b, Ui, "mockup v5");
        },
        b =>
        {
            b.Click("NavWorkspaces");
            b.Click("WorkspaceOpen-" + Id);
            b.WaitFor("DetailHeader");
            b.Pass(TimeSpan.FromMinutes(12));

            b.Click("agent-" + Ui);
            b.Click("agent-actions-stop");
            Assert.Contains("終端機", OneLine(b, "agent-actions"), StringComparison.Ordinal);
            b.Click("agent-stop-yes");

            AppBench.Until(() => b.Roles.Stopped.Count == 1, "The stop");
            Assert.Empty(b.Claudes);
        });
}
