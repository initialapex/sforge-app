using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The lead's question over its figure reads as words, without the marks of its markdown.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageQuestionTextTests
{
    private const string Marked = "Format check: should the answer use **bold** and `code`?";
    private const string Words = "Format check: should the answer use bold and code?";

    private static StageFigureViewModel Figure(AppBench b, string id) => Assert.Single(b.Figures, f => f.Id == id);

    private static void Ask(AppBench b, StageScene s, params string[] questions)
    {
        var asked = questions.Select((q, at) => new AskedQuestion("Q" + at, q, new("first"), new("second"))).ToArray();
        b.Hub.Apply(new PermissionRequested(DecisionBench.AskOf("q", asked) with { SessionId = s.Session }, b.Time.GetUtcNow()));
        ViewHost.Drain();
    }

    private static void Call(StageScene s, string agent, string id, string tool, object input) =>
        s.Hear(new ToolCalled(s.Session, id, tool, AgentTalk.Json(input)) { ParentToolUseId = agent });

    [Fact]
    [Trait("AC", "stage-question.no-symbols")]
    public void TheBubble_TheTooltip_AndTheSpokenName_HaveNoSymbols() => Run((b, s) =>
    {
        Ask(b, s, Marked);

        Assert.Equal("有 1 題要問你：" + Words, Figure(b, "lead").Speech);
        var tooltip = Assert.IsType<string>(b["agent-lead"].ToolTip);
        foreach (var shown in new[] { b.Text("agent-lead"), b.NameOf("agent-lead"), tooltip })
        {
            Assert.Contains("有 1 題要問你：" + Words, shown, StringComparison.Ordinal);
            Assert.DoesNotContain("**", shown, StringComparison.Ordinal);
            Assert.DoesNotContain("`", shown, StringComparison.Ordinal);
        }
    });

    [Fact]
    [Trait("AC", "stage-question.no-symbols")]
    public void InEnglish_TheQuestionHasNoSymbols() => Run((b, s) =>
    {
        Ask(b, s, Marked);

        var state = b.Hub.State;
        var stage = new StageBuilder(new Localizer(AppLocale.English), b.Time, state, state.Workspaces[0], true, TimeSpan.FromMinutes(10), new HashSet<string>()).Build();
        Assert.Equal("I have 1 question: " + Words, Assert.Single(stage.Figures, f => f.Id == "lead").Speech);
    });

    [Theory]
    [InlineData("**重點：**說明", "重點：說明")]
    [InlineData("前文**（注意）**後文", "前文（注意）後文")]
    [InlineData("這是**「引用」**的字", "這是「引用」的字")]
    [Trait("AC", "stage-question.cjk-bold")]
    public void BoldBesideAChineseCharacter_LeavesNoStars(string markdown, string words) => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Say("a", markdown);
        Ask(b, s, markdown);

        Assert.Equal("有 1 題要問你：" + words, Figure(b, "lead").Speech);
        Assert.Equal(words, Figure(b, "a").Speech);
    });

    [Fact]
    [Trait("AC", "stage-question.several")]
    public void SeveralQuestions_ShowTheWordsOfTheFirst() => Run((b, s) =>
    {
        Ask(b, s, Marked, "Which **size**?");

        Assert.Equal("有 2 題要問你：" + Words, Figure(b, "lead").Speech);
    });

    [Theory]
    [InlineData("Bash", "echo **a** `b`", "正在執行 echo **a** `b`")]
    [InlineData("Grep", "**/*_test_*.cs", "正在搜尋 **/*_test_*.cs")]
    [Trait("AC", "stage-question.literal-kept")]
    public void AnAction_KeepsItsCharacters_BesideAQuestionWithoutSymbols(string tool, string argument, string bubble) => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        Call(s, "a", "t1", tool, tool == "Bash" ? (object)new { command = argument } : new { pattern = argument });
        Ask(b, s, Marked);

        Assert.Equal(bubble, Figure(b, "a").Speech);
        Assert.Equal("有 1 題要問你：" + Words, Figure(b, "lead").Speech);
    });

    [Fact]
    [Trait("AC", "stage-question.literal-kept")]
    public void WhatIsNoMarkdown_StaysInTheQuestion() => Run((b, s) =>
    {
        Ask(b, s, "**Which** files: src/**/*.cs with List<int>?");

        Assert.Equal("有 1 題要問你：Which files: src/**/*.cs with List<int>?", Figure(b, "lead").Speech);
    });
}
