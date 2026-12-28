using System.Windows.Controls;
using System.Windows.Media;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The task of a terminal's lead is the first line of its prompt, however long that is.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class LongTaskTests
{
    private static readonly string Long = "請把操作手冊更新到最新的畫面" + string.Concat(Enumerable.Repeat("，並且逐頁核對每一個按鈕的名稱", 20));

    private static void WithTask(string task, Action<AppBench> test) => Run(
        (b, _) =>
        {
            b.Click("agent-" + Term);
            b.WaitFor("agent-readonly");
            test(b);
        },
        new BenchWork(Id) { Sessions = [Listed(Term, "lead", AgentActivity.Running)] },
        before: b => b.Hub.Apply(new TranscriptRead(Term, new TranscriptPart([Wrote(new UserText(Guid.Parse(Term), task))], true, false), AppBench.Now)));

    private static TextBlock LineOf(AppBench b)
    {
        return Below(b["agent-readonly"]).OfType<TextBlock>().Single(t => t.Text.StartsWith("唯讀", StringComparison.Ordinal));

        static IEnumerable<System.Windows.DependencyObject> Below(System.Windows.DependencyObject parent) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(parent))
            .Select(i => VisualTreeHelper.GetChild(parent, i)).SelectMany(c => Below(c).Prepend(c));
    }

    [Fact]
    [Trait("AC", "agent-chat.open")]
    public void TheReadOnlyLine_StaysOneLine_WithTheWholeTextInItsToolTip()
    {
        var oneLine = 0.0;
        WithTask("更新操作手冊", b => oneLine = LineOf(b).ActualHeight);
        WithTask(Long, b =>
        {
            var line = LineOf(b);
            Assert.Equal(oneLine, line.ActualHeight, 1.0);
            Assert.Equal(System.Windows.TextTrimming.CharacterEllipsis, line.TextTrimming);
            Assert.True(b.Place("agent-back").Right <= b.WindowWidth, "回到 lead is pushed out.");
            Assert.Contains("唯讀：lead · " + Long, b.ToolTips("agent-readonly"), StringComparison.Ordinal);
        });
    }

    [Fact]
    [Trait("AC", "stage.keys")]
    public void AScreenReader_HearsTheBeginningOfALongTask() => WithTask(Long, b =>
    {
        Assert.StartsWith("lead，終端機，請把操作手冊更新到最新的畫面，並且逐頁核對每一個按鈕的名稱，", b.NameOf("agent-" + Term), StringComparison.Ordinal);
        Assert.EndsWith("…，執行中，看對話", b.NameOf("agent-" + Term), StringComparison.Ordinal);
        Assert.InRange(b.NameOf("agent-" + Term).Length, 80, 110);
        Assert.Contains(Long, b.ToolTips("agent-" + Term), StringComparison.Ordinal);
    });
}
