using Sforge.App.Core.Chat;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The typing line names who works while only background subagents run (typing-subagent decision); null
/// <see cref="Sforge.App.Core.Bridge.HeaderView.TypingText"/> is the page's default, agent 正在工作….
/// </summary>
public sealed class ChatPanelTypingTests : IDisposable
{
    private static readonly RunningSubagent ChildProbe = new("a1", "general-purpose", "Child probe", Now.AddMinutes(-2));
    private static readonly RunningSubagent Verifier = new("a2", "sforge:verifier", "Verify two cases", Now.AddMinutes(-1));

    private readonly ChatHarness _h = new();

    public ChatPanelTypingTests()
    {
        // Workspace A's app agent ran one turn and ended it; the panel shows A.
        _h.Open(SA, A);
        _h.Say(SA, "start a background agent");
        _h.EndTurn(SA);
        _h.Panel.Show(A);
    }

    public void Dispose() => _h.Dispose();

    private void Subagents(params RunningSubagent[] running) => _h.Chat(new SubagentsChanged(SA, running));

    [Fact]
    [Trait("AC", "chat.typing-subagent")]
    public void OneSubagent_WithoutALeadTurn_IsNamed()
    {
        Subagents(ChildProbe);

        Assert.Equal("working", _h.Header.StateKey);
        Assert.Equal("subagent 正在工作：general-purpose - Child probe", _h.Header.TypingText);
    }

    [Fact]
    [Trait("AC", "chat.typing-subagent")]
    public void TwoSubagents_NameTheOldest_AndCountTheOther()
    {
        Subagents(ChildProbe, Verifier);

        Assert.Equal("subagent 正在工作：general-purpose - Child probe（另 1 個）", _h.Header.TypingText);
    }

    [Fact]
    [Trait("AC", "chat.typing-subagent")]
    public void LeadTurnRunning_KeepsTheDefaultTypingLine()
    {
        Subagents(ChildProbe);

        _h.Say(SA, "and also");

        // Null: the page shows its default, agent 正在工作….
        Assert.Equal("working", _h.Header.StateKey);
        Assert.Null(_h.Header.TypingText);
    }
}
