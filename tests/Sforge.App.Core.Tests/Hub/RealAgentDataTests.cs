using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>What only real agents do: they hand their result back by a tool, and an inner one ends with the one above it (real-agent-texts decision).</summary>
public sealed class RealAgentDataTests
{
    private const string Role = "7e5a0000-1111-2222-3333-444455556666";

    private static ToolCalled HandBack(string agent, string message) =>
        new(S1, "hand-" + agent, "SubagentHandback", StageFixture.Json(new { message })) { ParentToolUseId = agent };

    [Fact]
    [Trait("AC", "stage.list")]
    public void WhatAnAgentHandsBack_IsTheLastThingItSaid()
    {
        var f = new StageFixture();
        f.Start("a", "implementer", "one", background: true);
        f.Say("a", "First I look around.");
        f.Hear(HandBack("a", "All three fixed."));
        f.Hear(new ToolResult(S1, "hand-a", "Delivered.", false) { ParentToolUseId = "a" });
        f.End("a");

        Assert.Equal("All three fixed.", f["a"].LastText);
        Assert.Equal("All three fixed.", Assert.IsType<AgentMessage>(f.Lead.Agents.Single().Conversation.Entries[^1]).Text);
    }

    [Theory]
    [Trait("AC", "quiet.stop-subagent")]
    [InlineData(true)]
    [InlineData(false)]
    public void AnInnerAgent_ThatEndsBecauseTheOneAboveWasStopped_IsStopped(bool isOuterFirst)
    {
        var f = new StageFixture();
        f.Start("OUTER", "general-purpose", "outer", background: true);
        f.Start("INNER", "general-purpose", "inner", parent: "OUTER");
        Action[] ends =
        [
            () =>
            {
                f.Hear(new AgentTaskEnded(S1, "task-OUTER", "stopped"));
                f.Hear(new SubagentEnded(S1, "OUTER", "stopped"));
            },
            () => f.Hear(new ToolResult(S1, "INNER", "The tool use was rejected.", true) { ParentToolUseId = "OUTER" }),
        ];
        foreach (var end in isOuterFirst ? ends : ends.Reverse())
        {
            end();
        }

        f.Hear(new AgentTaskEnded(S1, "task-INNER", "stopped"));
        f.Hub.Apply(new AgentStoppedByDeveloper(S1, "OUTER", f.Time));

        Assert.Equal((StageAgentState.StoppedByDeveloper, StageAgentState.Stopped), (f["OUTER"].State, f["INNER"].State));
    }

    // A transcript has no end of a task: only the result of the call says that the inner one is over.
    [Fact]
    [Trait("AC", "quiet.stop-subagent")]
    public void WithoutAnEndOfItsOwn_TheInnerAgentOfAStoppedOne_IsStopped()
    {
        var f = new StageFixture();
        f.Start("OUTER", "general-purpose", "outer", background: true);
        f.Start("INNER", "general-purpose", "inner", parent: "OUTER");
        f.Hear(new AgentTaskEnded(S1, "task-OUTER", "stopped"));
        f.Hear(new ToolResult(S1, "INNER", "The tool use was rejected.", true) { ParentToolUseId = "OUTER" });

        Assert.Equal(StageAgentState.Stopped, f["INNER"].State);
    }

    [Theory]
    [Trait("AC", "roles.status")]
    [InlineData("New messages for you in thread 20261228-2122-stage-probe: run C:/tools/sforge.exe thread read 20261228-2122-stage-probe --new, then answer", "stage-probe")]
    [InlineData("New messages for you in thread settings: run sforge thread read settings --new", "settings")]
    [InlineData("\nCheck the manual.\nThen stop.", "Check the manual.")]
    public void ARolesTask_IsTheNameOfItsThread_OrTheFirstLine(string prompt, string task)
    {
        var f = new StageFixture([new ListedSession(Role, AgentActivity.Running, Now) { Role = "ui-ux" }]);
        f.Hub.Apply(new TranscriptRead(Role, new TranscriptPart([new TimedEvent(new UserText(Guid.Parse(Role), prompt), Now)], true, false), Now));

        Assert.Equal(task, f[Role].Task);
    }

    [Fact]
    [Trait("AC", "stage.sentence")]
    public void ATaskOfSeveralLines_IsItsFirstOne()
    {
        var f = new StageFixture();
        f.Command("c", "cd src\ndotnet test");

        Assert.Equal("cd src", f["c"].Task);
    }

    [Fact]
    [Trait("AC", "stage.figure-looks")]
    public void TheLead_WaitsForAForegroundAgent_ButNotWhileItDoesSomethingElseToo()
    {
        var f = new StageFixture();
        Assert.False(f.Stage.Lead!.WaitsForAgents);

        f.Start("a", "implementer", "one");
        f.Start("b", "implementer", "two");
        Assert.True(f.Stage.Lead!.WaitsForAgents);

        f.Tool(null, "t", "dotnet build");
        Assert.False(f.Stage.Lead!.WaitsForAgents);

        f.Result(null, "t", "ok");
        f.End("a");
        Assert.True(f.Stage.Lead!.WaitsForAgents);

        f.End("b");
        Assert.False(f.Stage.Lead!.WaitsForAgents);

        f.Start("c", "implementer", "three", background: true);
        Assert.False(f.Stage.Lead!.WaitsForAgents);
    }
}
