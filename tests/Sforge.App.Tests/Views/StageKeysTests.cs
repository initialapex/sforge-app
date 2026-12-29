using System.Windows;
using System.Windows.Input;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The stage by keyboard and by screen reader.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageKeysTests
{
    private static void Tab()
    {
        ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        ViewHost.Drain();
    }

    [Fact]
    [Trait("AC", "stage.keys")]
    public void TabComesOnceToTheStage_AndTheArrowsMoveInIt() => Run((b, s) =>
    {
        s.Start("a1", "implementer", "one");
        s.Start("a2", "implementer", "two");
        s.Start("a3", "implementer", "three");
        b.Focus("status-agents");

        Tab();
        Assert.Equal("agent-lead", AppBench.Focused);
        foreach (var (key, id) in ((Key, string)[])[
            (Key.Right, "a1"), (Key.Right, "a2"), (Key.Left, "a1"), (Key.End, "a3"), (Key.Right, "a3"), (Key.Home, "lead"), (Key.Left, "lead"), (Key.Right, "a1")])
        {
            Press(key);
            Assert.Equal("agent-" + id, AppBench.Focused);
        }

        Tab();
        Assert.DoesNotContain("agent-", AppBench.Focused ?? string.Empty, StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "stage.keys")]
    public void EveryFigure_SaysWhoItIs_WhatItDoes_AndWhatAPressDoes() => Run((b, s) =>
    {
        s.Start("a", "implementer", "共用訊息框");
        s.Say("a", "訊息框的高度改成跟著內容。");
        s.Start("w", "verifier", "驗收案例");
        s.Command("c", "dotnet test");
        s.EndTurn();
        Assert.Equal("implementer，共用訊息框，執行中，最後說：訊息框的高度改成跟著內容，看對話", b.NameOf("agent-a"));
        Assert.Equal("背景指令，dotnet test，執行中，看輸出", b.NameOf("agent-c"));
        Assert.StartsWith("lead，等 agent，", b.NameOf("agent-lead"), StringComparison.Ordinal);
        Assert.EndsWith("，回到 lead 的對話", b.NameOf("agent-lead"), StringComparison.Ordinal);

        s.Pass(9);
        s.Wait("w", "dotnet test");
        s.Pass(3);
        Assert.Equal("implementer，共用訊息框，沒動靜 12 分，開啟可以做的事", b.NameOf("agent-a"));
        Assert.Equal("verifier，驗收案例，等指令 3 分，看對話", b.NameOf("agent-w"));
    });

    [Fact]
    [Trait("AC", "stage.keys")]
    public void EnterOpensTheConversation_AndEscGoesBackToTheLead() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Say("a", "It works.");
        b.Focus("agent-lead");
        Press(Key.Right);

        Press(Key.Enter);
        b.WaitForRightChat("It works.");
        Assert.True(b.Shows("agent-readonly"));

        b.Shortcut(Key.Escape);
        b.WaitForRightChat(AppBench.TalkOf(AppBench.A, Id));
        Assert.False(b.Shows("agent-readonly"));
    });
}
