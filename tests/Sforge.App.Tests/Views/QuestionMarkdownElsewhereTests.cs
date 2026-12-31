using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Services;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using Sforge.App.Views.Markdown;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.Views;

/// <summary>What the markdown of a question looks like in the places that quote it, in Chinese text, and as a link.</summary>
public sealed class QuestionMarkdownElsewhereTests
{
    private static readonly AskedQuestion Marked = new("順序", "先做哪個？", new("先做 **Gui** 的 `fix`"), new("都不做"));

    private static void WithBench(Action<DecisionBench> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var bench = new DecisionBench();
        test(bench);
    });

    [Fact]
    [Trait("AC", "question-markdown.quoted-option")]
    public void TheReceiptOfTheAnswer_ShowsNoSymbols() => WithBench(b =>
    {
        b.Ask("q", Marked);
        b.Desk.Pick("q", 0, new QuestionPick([0]));
        b.Pass(5.1);
        using var view = new ViewHost(new WorkspaceDetailView { DataContext = b.Page }, 900);

        Assert.Equal("順序 → 先做 Gui 的 fix", TextOf(view["DetailQuestionAnsweredText-q"]));
        Assert.Equal("先做 **Gui** 的 `fix`", Assert.Single(b.Agents.Answers).Answer.Answers!["先做哪個？"]);
    });

    [Fact]
    [Trait("AC", "question-markdown.quoted-option")]
    public void TheReceipt_KeepsWhatTheDeveloperTyped() => WithBench(b =>
    {
        b.Ask("q", Marked);
        b.Desk.Pick("q", 0, new QuestionPick([], "改 __init__.py"));
        b.Desk.Send("q");
        using var view = new ViewHost(new WorkspaceDetailView { DataContext = b.Page }, 900);

        Assert.Equal("順序 → 改 __init__.py", TextOf(view["DetailQuestionAnsweredText-q"]));
    });

    [Fact]
    [Trait("AC", "question-markdown.quoted-option")]
    public void TheCountdownOnAnotherTab_ShowsNoSymbols() => WithBench(b =>
    {
        b.Ask("q", Marked);
        b.Desk.Pick("q", 0, new QuestionPick([0]));
        b.Page.SelectedTab = DetailTab.Spec;
        using var view = new ViewHost(new WorkspaceDetailView { DataContext = b.Page }, 900);

        Assert.Equal("5 秒後送出：先做 Gui 的 fix", TextOf(view["DetailBannerCountdown"]));
        AssertNoSymbols(AutomationProperties.GetHelpText(view["DetailBannerUndo"]));
    });

    [Fact]
    [Trait("AC", "question-markdown.quoted-option")]
    public void TheRowOfTheWorkspace_ShowsNoSymbols() => WithBench(b =>
    {
        b.Ask("q", Marked);
        b.Desk.Pick("q", 0, new QuestionPick([0]));
        using var view = new ViewHost(new WorkspacesView { DataContext = ListOf(b) }, 820);

        Assert.Equal("將送出：先做 Gui 的 fix · 5 秒後送出", TextOf(view["WorkspaceReason-w1"]));
        AssertNoSymbols(AutomationProperties.GetHelpText(view["WorkspaceUndo-w1"]));
    });

    [Theory]
    [InlineData("**重點：**說明", "重點：", "重點：說明")]
    [InlineData("前文**（注意）**後文", "（注意）", "前文（注意）後文")]
    [InlineData("這是**「引用」**的字", "「引用」", "這是「引用」的字")]
    [InlineData("看**`a.cs`**這個檔", "a.cs", "看a.cs這個檔")]
    [Trait("AC", "question-markdown.cjk-bold")]
    public void BoldBesideAChineseCharacter_IsBold(string markdown, string bold, string words) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var inlines = new MarkdownRenderer(new FakeLinkOpener()).RenderInlines(markdown);

        Assert.Equal(words, MarkdownRenderer.PlainText(markdown));
        Assert.Equal(bold, string.Concat(Flat(Assert.Single(inlines.OfType<Bold>()).Inlines).OfType<Run>().Select(r => r.Text)));
    });

    [Theory]
    [InlineData("2 ** 3 ** 4")]
    [InlineData("a**b")]
    [InlineData("檔名 src/**/*.cs 都算")]
    [Trait("AC", "question-markdown.cjk-bold")]
    public void StarsThatAreNoEmphasis_StayAsWritten(string text) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        Assert.Equal(text, MarkdownRenderer.PlainText(text));
        Assert.Equal("重點：說明", MarkdownRenderer.PlainText("**重點：**說明"));
    });

    [Fact]
    [Trait("AC", "question-markdown.link-color")]
    public void ALink_HasTheLinkColorOfTheTheme() => WithBench(b =>
    {
        b.Chat(new AssistantText(S, "先看[說明頁](https://example.com)，再決定要怎麼做這件事情。\n\n| 項目 | 連結 |\n|---|---|\n| 甲 | [另一頁](https://example.org) |"));
        b.Ask("q", Scope);
        using var view = new ViewHost(new WorkspaceDetailView { DataContext = b.Page }, 900);
        var background = view["DetailQuestionBackground-q-0"];
        var expected = ((SolidColorBrush)background.FindResource("App.Brush.Running")).Color;

        var links = Descendants(background).OfType<TextBlock>().SelectMany(t => Flat(t.Inlines)).OfType<Hyperlink>().ToList();
        Assert.Equal(2, links.Count);
        Assert.All(links, link => Assert.Equal(expected, ((SolidColorBrush)link.Foreground).Color));
    });

    private static WorkspacesViewModel ListOf(DecisionBench b) =>
        new(b.Hub, new FakeWorkspaceSource(), b.Localizer, b.H.Time, null, null, null, null, null, desk: b.Desk);

    private static void AssertNoSymbols(string text)
    {
        Assert.NotEmpty(text);
        Assert.DoesNotContain("**", text, StringComparison.Ordinal);
        Assert.DoesNotContain("`", text, StringComparison.Ordinal);
    }

    private static string TextOf(FrameworkElement element) =>
        string.Concat(Flat(((TextBlock)element).Inlines).OfType<Run>().Select(r => r.Text));

    private static IEnumerable<Inline> Flat(IEnumerable<Inline> inlines) =>
        inlines.SelectMany(i => i is Span span ? Flat(span.Inlines).Prepend(i) : [i]);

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
