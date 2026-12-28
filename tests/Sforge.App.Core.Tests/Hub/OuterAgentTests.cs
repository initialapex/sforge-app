using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>An agent that waits for one that it started is quiet only once that one is too (outer-not-quiet decision).</summary>
public sealed class OuterAgentTests
{
    [Fact]
    [Trait("AC", "quiet.mark")]
    public void WhileAnAgentBelowItActs_ItIsNotQuiet_AndWhenAllAreQuietItIs()
    {
        var f = new StageFixture();
        f.Start("OUTER", "general-purpose", "outer");
        f.Start("MIDDLE", "general-purpose", "middle", parent: "OUTER");
        f.Start("INNER", "Explore", "inner", parent: "MIDDLE");
        f.Start("OTHER", "implementer", "other", background: true);
        f.Pass(9);
        f.Say("INNER", "still here");
        f.Pass(3);

        Assert.Equal((StageAgentState.Working, StageAgentState.Working), (f["OUTER"].State, f["MIDDLE"].State));
        Assert.Equal(StageAgentState.Quiet, f["OTHER"].State);

        f.Pass(7);
        Assert.All((string[])["OUTER", "MIDDLE", "INNER"], id => Assert.Equal(StageAgentState.Quiet, f[id].State));
        Assert.Equal(Now, f["OUTER"].LastActionAt);
    }

    [Fact]
    [Trait("AC", "quiet.mark")]
    public void OneBelowThatWaitsForItsCommand_HoldsIt_AndOneThatEndedDoesNot()
    {
        var f = new StageFixture();
        f.Start("OUTER", "general-purpose", "outer");
        f.Start("INNER", "Explore", "inner", parent: "OUTER", background: true);
        f.Wait("INNER", "dotnet test");
        f.Pass(12);
        Assert.Equal(StageAgentState.Working, f["OUTER"].State);

        f.End("INNER");
        f.Pass(10);
        Assert.Equal(StageAgentState.Quiet, f["OUTER"].State);
    }

    [Fact]
    [Trait("AC", "quiet.mark")]
    public void ATerminalsLead_BehindItsAgent_IsNotQuiet()
    {
        const string term = "9e5a0000-1111-2222-3333-444455556666";
        var f = new StageFixture([new ListedSession(term, AgentActivity.Running, Now) { Role = "lead" }]);
        f.Hub.Apply(new TranscriptRead(term, new TranscriptPart(
            [
                new TimedEvent(new UserText(S2, "go"), Now),
                new TimedEvent(new ToolCalled(S2, "x", "Agent", StageFixture.Json(new { subagent_type = "Explore", description = "look", prompt = "look" })), Now),
                new TimedEvent(new AssistantText(S2, "found 3") { ParentToolUseId = "x" }, Now.AddMinutes(11)),
            ], true, false), Now));
        f.Pass(12);
        Assert.Equal((StageAgentState.Working, StageAgentState.Working), (f[term].State, f["x"].State));

        f.Pass(10);
        Assert.Equal((StageAgentState.Quiet, StageAgentState.Quiet), (f[term].State, f["x"].State));
    }
}
