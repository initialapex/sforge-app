using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>While something waits for the developer, the next line says what still works (working-under-need).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageBehindNeedTests
{
    private static string Also(AppBench b) => string.Join(' ', b.Text("status-also").Split('\n'));

    [Fact]
    [Trait("AC", "stage.behind-need")]
    public void ItNamesWhatRuns_AndLeavesWhenNothingDoes() => Run(
        (b, s) =>
        {
            s.Command("c", "dotnet test");
            s.AskTwo();

            Assert.Equal("需要你 lead 問了 2 題", b.NameOf("status-text"));
            Assert.Equal("進行中 1 個 agent、1 個背景指令正在執行", Also(b));
            Assert.True(b.Place("status-also").Top >= b.Place("status-text").Bottom);

            s.End("c");
            s.Pass(17);
            Assert.Equal("進行中 ui-ux 正在做 mockup v5 已 17 分鐘 看對話", Also(b));
            Assert.Equal("看對話", b.Text("status-also-show"));

            s.Put(new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Idle)] });
            Assert.False(b.Shows("status-also"));
            Assert.Equal("需要你 lead 問了 2 題", b.NameOf("status-text"));
        },
        new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Running)] },
        before: b => b.Hub.Apply(new TranscriptRead(Ui, new TranscriptPart([Wrote(new UserText(Guid.Parse(Ui), "mockup v5"))], true, false), AppBench.Now)));

    [Fact]
    [Trait("AC", "stage.behind-need")]
    public void TheAgentThatAsks_IsNotCounted() => Run((b, s) =>
    {
        s.Start("v", "verifier", "驗收案例");
        s.Start("i", "implementer", "共用訊息框");
        s.AskPermission("v");

        Assert.Equal("進行中 implementer 正在做共用訊息框 已 0 分鐘 看對話", Also(b));
    });
}
