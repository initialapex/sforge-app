using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The one list of a workspace's agents that the sentence, the stage and the list read (agent-list-shape).</summary>
public sealed class AgentListTests
{
    private const string Ui = "7e5a0000-1111-2222-3333-444455556666";
    private const string Art = "8e5a0000-1111-2222-3333-444455556666";
    private const string Term = "9e5a0000-1111-2222-3333-444455556666";

    private static ListedSession Listed(string id, string role, AgentActivity activity) => new(id, activity, Now) { Role = role };

    private static void Read(StageFixture f, string session, bool isFromStart, params (ChatEvent Event, double Minutes)[] events) =>
        f.Hub.Apply(new TranscriptRead(session, new TranscriptPart([.. events.Select(e => new TimedEvent(e.Event, Now.AddMinutes(e.Minutes)))], isFromStart, false), f.Time));

    // ---------- stage.nested ----------

    [Theory]
    [Trait("AC", "stage.nested")]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAgentOfAnAgent_IsInTheList_BelowTheOneThatStartedIt(bool background)
    {
        var f = new StageFixture();
        f.Start("OUTER", "general-purpose", "outer work", background: background);
        f.Pass(1);
        f.Start("INNER", "Explore", "inner work", parent: "OUTER");

        Assert.Equal(["OUTER", "INNER"], f.Stage.Agents.Select(a => a.Id));
        Assert.Equal((null, StageAgentState.Working, StageAgentKind.Subagent), (f["OUTER"].Parent, f["OUTER"].State, f["OUTER"].Kind));
        Assert.Equal(("OUTER", StageAgentState.Working, "Explore", "inner work"), (f["INNER"].Parent, f["INNER"].State, f["INNER"].Name, f["INNER"].Task));
        Assert.Equal((Now, Now.AddMinutes(1)), (f["OUTER"].StartedAt, f["INNER"].StartedAt));
    }

    [Fact]
    [Trait("AC", "stage.nested")]
    public void TheEndOfTheInnerOne_EndsOnlyThatOne()
    {
        var f = new StageFixture();
        f.Start("OUTER", "general-purpose", "outer work");
        f.Start("INNER", "Explore", "inner work", parent: "OUTER");
        f.Say("INNER", "Found six places.");
        f.Pass(2);
        f.End("INNER");

        Assert.Equal((false, StageAgentState.Done, "Found six places."), (f["INNER"].IsRunning, f["INNER"].State, f["INNER"].LastText));
        Assert.Equal(Now.AddMinutes(2), f["INNER"].EndedAt);
        Assert.Equal((true, StageAgentState.Working), (f["OUTER"].IsRunning, f["OUTER"].State));
    }

    [Fact]
    [Trait("AC", "stage.nested")]
    public void APluginsAgent_HasItsNameWithoutThePlugin_AndTheLeadIsApart()
    {
        var f = new StageFixture();
        f.Start("v", "sforge:verifier", "驗收案例");
        f.Command("c", "dotnet test");

        Assert.Equal("verifier", f["v"].Name);
        Assert.Equal((StageAgentKind.Command, "dotnet test", "task-c"), (f["c"].Kind, f["c"].Task, f["c"].TaskId));
        Assert.Equal((AgentStage.LeadId, StageAgentKind.Lead), (f.Stage.Lead?.Id, f.Stage.Lead?.Kind));
    }

    [Theory]
    [Trait("AC", "stage.nested")]
    [InlineData("failed", StageAgentState.Failed)]
    [InlineData("stopped", StageAgentState.Stopped)]
    [InlineData("killed", StageAgentState.Stopped)]
    public void AnAgentThatDidNotFinish_SaysHowItEnded(string status, StageAgentState state)
    {
        var f = new StageFixture();
        f.Start("a", "implementer", "work", background: true);
        f.End("a", status);

        Assert.Equal((false, state), (f["a"].IsRunning, f["a"].State));
    }

    [Fact]
    [Trait("AC", "stage.nested")]
    public void WhenClaudeEnds_NothingOfItRunsAnyMore()
    {
        var f = new StageFixture();
        f.Start("OUTER", "general-purpose", "outer work", background: true);
        f.Start("INNER", "Explore", "inner work", parent: "OUTER");
        f.Command("c", "server");
        f.Hub.Apply(new AgentSessionEnded(S1, false, 1, "boom", f.Time));

        Assert.Equal(3, f.Stage.Agents.Count);
        Assert.All(f.Stage.Agents, a => Assert.False(a.IsRunning));
    }

    // ---------- roles.status ----------

    [Fact]
    [Trait("AC", "roles.status")]
    public void ARoleAndATerminalsLead_AreInTheList_WithWhatTheirTranscriptsSay()
    {
        var f = new StageFixture([Listed(Ui, "ui-ux", AgentActivity.Running), Listed(Term, "lead", AgentActivity.Running)]);
        Read(f, Ui, true, (new UserText(S2, "Draw the settings page."), 0), (new AssistantText(S2, "The buttons wrap."), 3), (new ToolCalled(S2, "t", "Read", StageFixture.Json(new { file_path = "a.md" })), 4));
        Read(f, Term, true, (new UserText(S2, "更新操作手冊"), 1), (new AssistantText(S2, "第三章寫完了。"), 5));
        f.Pass(6);

        var ui = f[Ui];
        Assert.Equal((StageAgentKind.Role, "ui-ux", StageAgentState.Working), (ui.Kind, ui.Name, ui.State));
        Assert.Equal((Now, Now.AddMinutes(4), "The buttons wrap."), (ui.StartedAt, ui.LastActionAt, ui.LastText));
        Assert.Equal("Draw the settings page.", ui.Task);
        var terminal = f[Term];
        Assert.Equal((StageAgentKind.Terminal, "lead", StageAgentState.Working), (terminal.Kind, terminal.Name, terminal.State));
        Assert.Equal((Now.AddMinutes(1), "第三章寫完了。", "更新操作手冊"), (terminal.StartedAt, terminal.LastText, terminal.Task));
        Assert.Equal(StageAgentKind.Lead, f.Stage.Lead?.Kind);
    }

    [Fact]
    [Trait("AC", "roles.status")]
    public void ANewTurn_StartsWithItsMessage()
    {
        var f = new StageFixture([Listed(Ui, "ui-ux", AgentActivity.Running)]);
        Read(f, Ui, true, (new UserText(S2, "v4"), 0), (new AssistantText(S2, "v4 is done."), 3));
        Read(f, Ui, false, (new UserText(S2, "v5"), 10));
        f.Pass(12);

        Assert.Equal((Now.AddMinutes(10), "v5"), (f[Ui].StartedAt, f[Ui].Task));
    }

    [Fact]
    [Trait("AC", "roles.status")]
    public void WithoutATranscript_NobodyGuesses()
    {
        var f = new StageFixture([Listed(Ui, "ui-ux", AgentActivity.Running)]);

        var ui = f[Ui];
        Assert.Equal((StageAgentState.Working, "ui-ux", string.Empty), (ui.State, ui.Name, ui.Task));
        Assert.Equal((null, null, null), (ui.StartedAt, ui.LastActionAt, ui.LastText));
    }

    [Fact]
    [Trait("AC", "roles.status")]
    public void TheAppsOwnSession_IsTheLeadOnly_AndAnIdleRoleDoesNotRun()
    {
        var f = new StageFixture([Listed(S1.ToString(), "lead", AgentActivity.Running), Listed(Art, "art-designer", AgentActivity.Idle)]);

        var art = Assert.Single(f.Stage.Agents);
        Assert.Equal((Art, StageAgentState.Idle, false), (art.Id, art.State, art.IsRunning));
        Assert.NotNull(f.Stage.Lead);
    }

    [Fact]
    [Trait("AC", "roles.status")]
    public void TheSubagentsOfATerminalsLead_AreInTheListToo()
    {
        var f = new StageFixture([Listed(Term, "lead", AgentActivity.Running)], hasLead: false);
        Read(f, Term, true,
            (new UserText(S2, "go"), 0),
            (new ToolCalled(S2, "x", "Agent", StageFixture.Json(new { description = "找用法", subagent_type = "Explore", prompt = "Find." })), 1),
            (new AssistantText(S2, "找到 6 處。") { ParentToolUseId = "x" }, 2));

        Assert.Null(f.Stage.Lead);
        Assert.Equal([Term, "x"], f.Stage.Agents.Select(a => a.Id));
        Assert.Equal((Term, "Explore", "找用法", "找到 6 處。", Term), (f["x"].Parent, f["x"].Name, f["x"].Task, f["x"].LastText, f["x"].ListedSessionId));
        Assert.True(f["x"].IsRunning);
    }
}
