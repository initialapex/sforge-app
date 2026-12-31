using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.Core.Chat;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.Views;

/// <summary>The card of a question shows the agent's markdown rendered, and answers with the agent's own text.</summary>
public sealed class QuestionMarkdownTests
{
    private const string Background = "DetailQuestionBackground-q-0";
    private const string Toggle = "DetailQuestionBackgroundToggle-q-0";

    private const string TableText = """
        拆分成兩個任務，**先修正**再加功能：

        | # | Repository | Type | Request | Depends |
        |---|------------|------|---------|---------|
        | 1 | PmicGui | fix | 依照暫存器表修正設定檔的種子資料，並且同步更新提到這個議題的文件與註解，最後重新產生範例檔案 | none |
        | 2 | Converter | feat | 開放時間單位 | first |

        表格後面的說明。
        """;

    private static readonly AskedQuestion Marked = new(
        "格式",
        "原因有**甲粗**和`甲碼`。\n問題有**乙粗**和`乙碼`？",
        new("選項**丙粗**和`丙碼`", "優點：**丁粗**和`丁碼`。缺點：**戊粗**和`戊碼`。建議：**己粗**和`己碼`。"),
        new("另一個**庚粗**", "優點：快。缺點：醜。"));

    private static void WithBench(Action<DecisionBench> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var bench = new DecisionBench();
        test(bench);
    });

    [Fact]
    [Trait("AC", "question-markdown.background")]
    public void TheBackground_IsFormatted_AndStillFoldsToThreeLines() => WithBench(b =>
    {
        b.Chat(new AssistantText(S, "第一行有**粗體**和`程式碼`。\n\n第二段。\n\n第三段。\n\n第四段。\n\n最後一段。"));
        b.Ask("q", Scope);
        var view = Layout(b, 900);

        AssertFormatted(view, Background, "粗體", "程式碼");
        Assert.Equal(60, Element(view, Background).ActualHeight, 1.0);

        Press(view, Toggle);
        AssertFormatted(view, Background, "粗體", "程式碼");
        AssertInside(view, Background, "最後一段");

        Press(view, Toggle);
        Assert.Equal(60, Element(view, Background).ActualHeight, 1.0);
    });

    [Fact]
    [Trait("AC", "question-markdown.all-texts")]
    public void EveryTextOfTheCard_IsFormatted() => WithBench(b =>
    {
        b.Ask("q", Marked);
        var view = Layout(b, 900);

        AssertFormatted(view, "DetailQuestionCause-q-0", "甲粗", "甲碼");
        AssertFormatted(view, "DetailQuestionText-q-0", "乙粗", "乙碼");
        AssertFormatted(view, "DetailQuestionOption-q-0-0", "丙粗", "丙碼");
        AssertFormatted(view, "DetailQuestionOptionPros-q-0-0", "丁粗", "丁碼");
        AssertFormatted(view, "DetailQuestionOptionCons-q-0-0", "戊粗", "戊碼");
        AssertFormatted(view, "DetailQuestionWhy-q-0", "己粗", "己碼");
        AssertNoSymbols(TextOf(view, "DetailQuestion-q"));
    });

    [Fact]
    [Trait("AC", "question-markdown.all-texts")]
    public void AnOptionDescriptionInNoFormat_AndTheOverview_ShowNoSymbols() => WithBench(b =>
    {
        b.Ask("q", new AskedQuestion("一", "哪個？", new("選**這個**", "只改`一個檔案`"), new("乙")), Limit);
        b.Card.Cards[0].Options[0].IsSelected = true;
        var view = Layout(b, 900);

        AssertFormatted(view, "DetailQuestionOption-q-0-0", "這個", "一個檔案");
        Assert.Contains("選這個", TextOf(view, "DetailQuestionIndex-q-0"), StringComparison.Ordinal);
        AssertNoSymbols(TextOf(view, "DetailQuestion-q"));
    });

    [Fact]
    [Trait("AC", "question-markdown.all-texts")]
    public void TheCancelledCard_IsFormattedToo() => WithBench(b =>
    {
        b.Ask("q", Marked);
        b.Card.Cards[0].Options[0].IsSelected = true;
        b.Withdraw("q");
        var view = Layout(b, 900);
        AssertNoSymbols(TextOf(view, "DetailQuestionCancelled-q"));

        Press(view, "DetailQuestionCancelledDetails-q");

        AssertFormatted(view, "DetailQuestionCancelled-q", "乙粗", "乙碼");
        AssertFormatted(view, "DetailQuestionCancelledOption-q-0-0", "丙粗", "丙碼");
        AssertNoSymbols(TextOf(view, "DetailQuestionCancelled-q"));
    });

    [Fact]
    [Trait("AC", "question-markdown.all-texts")]
    public void TheAccessibleNames_HoldTheWordsWithoutSymbols() => WithBench(b =>
    {
        b.Ask("q", Marked);
        var view = Layout(b, 900);

        Assert.Contains("選項丙粗和丙碼", AutomationProperties.GetName(Element(view, "DetailQuestionOption-q-0-0")), StringComparison.Ordinal);
        Assert.Contains("乙粗和乙碼", AutomationProperties.GetName(Element(view, "DetailQuestionCard-q-0")), StringComparison.Ordinal);
        var card = Element(view, "DetailQuestion-q");
        foreach (var element in Descendants(card).Prepend(card))
        {
            AssertNoSymbols(AutomationProperties.GetName(element));
            AssertNoSymbols(AutomationProperties.GetHelpText(element));
        }
    });

    [Theory]
    [InlineData(900)]
    [InlineData(500)]
    [Trait("AC", "question-markdown.table")]
    public void ATableInTheBackground_HasAlignedColumns_AndNothingIsCut(double width) => WithBench(b =>
    {
        b.Chat(new AssistantText(S, TableText));
        b.Ask("q", Scope);
        var view = Layout(b, width);
        Press(view, Toggle);

        var text = TextOf(view, Background);
        Assert.DoesNotContain("|", text, StringComparison.Ordinal);
        Assert.DoesNotContain("---", text, StringComparison.Ordinal);
        AssertNoSymbols(text);

        string[][] columns = [["Repository", "PmicGui", "Converter"], ["Type", "fix", "feat"], ["Request", "依照", "開放"], ["Depends", "none", "first"]];
        foreach (var column in columns)
        {
            var lefts = column.Select(word => Place(view, Background, word).Left).ToList();
            Assert.True(lefts.Max() - lefts.Min() < 1, $"{string.Join(", ", column)} start at {string.Join(", ", lefts)}.");
        }

        var starts = columns.Select(column => Place(view, Background, column[0]).Left).ToList();
        Assert.Equal(starts.Order(), starts);
        Assert.Equal(starts.Count, starts.Distinct().Count());

        // The text before, the header, the rows and the text after come below each other.
        var tops = new[] { "先修正", "Repository", "PmicGui", "Converter", "表格後面" }.Select(word => Place(view, Background, word).Top).ToList();
        Assert.True(tops.Zip(tops.Skip(1)).All(t => t.First < t.Second), string.Join(", ", tops));

        // The long cell wraps and shows to its end, above the next row.
        Assert.True(Place(view, Background, "範例檔案").Top > Place(view, Background, "依照").Top + 5, "The long cell does not wrap.");
        Assert.True(Place(view, Background, "範例檔案").Bottom <= Place(view, Background, "Converter").Top + 1, "The long cell runs into the next row.");
        foreach (var word in columns.SelectMany(c => c).Append("範例檔案").Append("表格後面的說明"))
        {
            AssertInside(view, Background, word);
        }
    });

    [Fact]
    [Trait("AC", "question-markdown.table")]
    public void ABackgroundWithATable_FoldsToThreeLines() => WithBench(b =>
    {
        b.Chat(new AssistantText(S, TableText));
        b.Ask("q", Scope);
        var view = Layout(b, 900);

        Assert.DoesNotContain("|", TextOf(view, Background), StringComparison.Ordinal);
        Assert.Equal(60, Element(view, Background).ActualHeight, 1.0);
        Assert.Contains("展開背景", TextOf(view, Toggle), StringComparison.Ordinal);

        Press(view, Toggle);
        Assert.True(Element(view, Background).ActualHeight > 100);
        Press(view, Toggle);
        Assert.Equal(60, Element(view, Background).ActualHeight, 1.0);
    });

    [Fact]
    [Trait("AC", "question-markdown.answer-unchanged")]
    public void TheAgentGetsItsOwnLabel_ThoughTheCardShowsItFormatted() => WithBench(b =>
    {
        b.Ask("q", Marked);
        b.Card.Cards[0].Options[0].IsSelected = true;
        var view = Layout(b, 900);
        AssertNoSymbols(TextOf(view, "DetailQuestion-q"));

        b.Pass(5.1);

        Assert.Equal(
            new Dictionary<string, string> { [Marked.Question] = "選項**丙粗**和`丙碼`" },
            Assert.Single(b.Agents.Answers).Answer.Answers);
    });

    [Fact]
    [Trait("AC", "question-markdown.pr-link")]
    public void APrQuestion_IsFormattedAroundItsLink() => WithBench(b =>
    {
        const string Url = "https://github.com/o/r/pull/7";
        b.Ask("q", new AskedQuestion("PR", $"**請看** PR {Url} 的`develop`合併了嗎？", new("已合併"), new("要再改")));
        var view = Layout(b, 900);

        AssertFormatted(view, "DetailQuestionText-q-0", "請看", "develop");
        Assert.Equal($"請看 PR {Url} 的develop合併了嗎？", TextOf(view, "DetailQuestionText-q-0"));
        var link = Assert.Single(Texts(view, "DetailQuestionText-q-0").SelectMany(t => Inlines(t.Inlines)).OfType<Hyperlink>());
        ((IInvokeProvider)ContentElementAutomationPeer.CreatePeerForElement(link).GetPattern(PatternInterface.Invoke)).Invoke();
        Assert.Equal([Url], b.Links.Opened);
        Assert.Empty(b.Agents.Answers);
        Assert.All(b.Card.Cards[0].Options, o => Assert.False(o.IsSelected));
    });

    // ---------- what the card shows ----------

    private static void AssertNoSymbols(string text)
    {
        Assert.DoesNotContain("**", text, StringComparison.Ordinal);
        Assert.DoesNotContain("`", text, StringComparison.Ordinal);
    }

    private static void AssertFormatted(FrameworkElement view, string id, string bold, string code)
    {
        AssertNoSymbols(TextOf(view, id));
        Assert.Equal(FontWeights.Bold, RunOf(view, id, bold).Run.FontWeight);
        var (block, run) = RunOf(view, id, code);
        Assert.NotEqual(block.FontFamily, run.FontFamily);
    }

    private static (TextBlock Block, Run Run) RunOf(FrameworkElement view, string id, string word) =>
        Texts(view, id).SelectMany(t => Inlines(t.Inlines).OfType<Run>().Select(r => (t, r)))
            .FirstOrDefault(x => x.r.Text.Contains(word, StringComparison.Ordinal)) is { r: not null } found
            ? found
            : throw new Xunit.Sdk.XunitException($"{id} does not show {word}: {TextOf(view, id)}");

    // Where the first line of a word is, in the coordinates of the view.
    private static Rect Place(FrameworkElement view, string id, string word)
    {
        var (block, run) = RunOf(view, id, word);
        var at = run.ContentStart.GetPositionAtOffset(run.Text.IndexOf(word, StringComparison.Ordinal))!;
        var end = run.ContentStart.GetPositionAtOffset(run.Text.IndexOf(word, StringComparison.Ordinal) + word.Length)!;
        var box = at.GetCharacterRect(LogicalDirection.Forward);
        box.Union(end.GetCharacterRect(LogicalDirection.Backward));
        return block.TransformToAncestor(view).TransformBounds(box);
    }

    private static void AssertInside(FrameworkElement view, string id, string word)
    {
        var element = Element(view, id);
        var box = element.TransformToAncestor(view).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
        box.Inflate(1, 1);
        var place = Place(view, id, word);
        Assert.True(box.Contains(place), $"{word} at {place} is cut by {box}.");
    }

    private static FrameworkElement Layout(DecisionBench b, double width)
    {
        var view = new WorkspaceDetailView { DataContext = b.Page };
        view.Measure(new Size(width, 6000));
        view.Arrange(new Rect(0, 0, width, 6000));
        Settle(view);
        return view;
    }

    // What waits on the dispatcher, such as whether a text is cut, and the layout after it.
    private static void Settle(FrameworkElement view)
    {
        view.UpdateLayout();
        view.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
        view.UpdateLayout();
    }

    private static void Press(FrameworkElement view, string id)
    {
        ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(Element(view, id)).GetPattern(PatternInterface.Toggle)).Toggle();
        Settle(view);
    }

    private static string TextOf(FrameworkElement view, string id) =>
        string.Join("\n", Texts(view, id).Select(t => string.Concat(Inlines(t.Inlines).Select(i => i switch
        {
            Run run => run.Text,
            LineBreak => "\n",
            _ => string.Empty,
        }))));

    private static List<TextBlock> Texts(FrameworkElement view, string id)
    {
        var element = Element(view, id);
        return [.. Descendants(element).Prepend(element).OfType<TextBlock>().Where(IsDrawn)];
    }

    private static IEnumerable<Inline> Inlines(IEnumerable<Inline> inlines) =>
        inlines.SelectMany(i => i is Span span ? Inlines(span.Inlines).Prepend(i) : [i]);

    private static FrameworkElement Element(DependencyObject root, string id) =>
        Descendants(root).OfType<FrameworkElement>().FirstOrDefault(e => AutomationProperties.GetAutomationId(e) == id && IsDrawn(e))
        ?? throw new Xunit.Sdk.XunitException(id + " is not shown.");

    private static bool IsDrawn(FrameworkElement element)
    {
        for (DependencyObject? at = element; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return element.ActualHeight > 0;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}
