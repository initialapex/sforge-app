using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The list of every agent of the workspace, which takes the place of the stage.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageListTests
{
    [Fact]
    [Trait("AC", "stage.list")]
    public void TheRunningOnesAreAbove_AndTheOthersBelow_TheNewestFirst() => Run(
        (b, s) =>
        {
            for (var n = 1; n <= 11; n++)
            {
                s.Start($"old{n:00}", "implementer", "work " + n);
                s.Say($"old{n:00}", $"Done with {n}.");
                s.Pass(2);
                s.End($"old{n:00}", n == 3 ? "failed" : "completed");
            }

            s.Start("run1", "verifier", "驗收案例");
            s.Pass(4);
            s.Say("run1", "Case 8 passed.");
            Assert.Equal("看 13 個 agent", string.Concat(b.Text("status-agents").Split('\n')));

            b.Click("status-agents");

            Assert.False(b.Shows("status-stage"));
            Assert.Equal("收起清單", b.Text("status-agents"));
            Assert.Contains("沒有在執行 11 個", b.AllText, StringComparison.Ordinal);
            string[] rows = [.. b.Ids("agent-").Select(id => id["agent-".Length..])];
            Assert.Equal(["run1", Ui], rows.Take(2).Order(StringComparer.Ordinal).Reverse());
            Assert.Equal(Enumerable.Range(1, 11).Reverse().Select(n => $"old{n:00}"), rows.Skip(2));

            var running = b.Text("agent-run1");
            Assert.All((string[])["verifier", "驗收案例", "4 分鐘"], t => Assert.Contains(t, running, StringComparison.Ordinal));
            Assert.Contains("會議室", b.Text("agent-" + Ui), StringComparison.Ordinal);
            var ended = b.Text("agent-old05");
            Assert.All((string[])["implementer", "work 5", "「Done with 5.」", "2 分鐘"], t => Assert.Contains(t, ended, StringComparison.Ordinal));
            Assert.Contains("失敗", b.Text("agent-old03"), StringComparison.Ordinal);

            b.Click("status-agents");
            Assert.True(b.Shows("status-stage"));
        },
        new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Running)] });

    [Fact]
    [Trait("AC", "stage.list")]
    public void WithACommand_TheyAreItemsOfWork() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Command("c", "dotnet test");

        Assert.Equal("看 2 項工作", string.Concat(b.Text("status-agents").Split('\n')));
    });
}
