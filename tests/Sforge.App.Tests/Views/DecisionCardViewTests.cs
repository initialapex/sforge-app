using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.Views;

/// <summary>The decision cards as 概要 and 規格 draw them: the order of the parts, and what is folded or left out.</summary>
public sealed class DecisionCardViewTests
{
    private static readonly AskedQuestion Full = new(
        "匯出格式",
        "格式還沒定。\n要匯出成哪一種格式？",
        new("CSV", "優點：不用加套件；任何工具都能開。缺點：可能吃掉前面的 0。建議：倉庫只需要看清單。"),
        new("Excel", "優點：可以加篩選。缺點：要加套件。"));

    private static void WithBench(Action<DecisionBench> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var bench = new DecisionBench();
        test(bench);
    });

    [Fact]
    [Trait("AC", "decision-card.full-format")]
    public void AQuestion_ShowsItsPartsInOrder() => WithBench(b =>
    {
        b.Ask("q", Full);
        var view = Layout(b.Page);

        AssertInOrder(
            view,
            "DetailQuestionCause-q-0", "DetailQuestionText-q-0", "DetailQuestionOption-q-0-0", "DetailQuestionOption-q-0-1", "DetailQuestionWhy-q-0");
        Assert.Contains("格式還沒定", TextOf(view, "DetailQuestionCause-q-0"), StringComparison.Ordinal);
        Assert.Contains("不用加套件", TextOf(view, "DetailQuestionOptionPros-q-0-0"), StringComparison.Ordinal);
        Assert.Contains("可能吃掉前面的 0", TextOf(view, "DetailQuestionOptionCons-q-0-0"), StringComparison.Ordinal);
        Assert.Contains("建議", TextOf(view, "DetailQuestionOptionRecommend-q-0-0"), StringComparison.Ordinal);
        Assert.False(Shown(view, "DetailQuestionOptionRecommend-q-0-1"));

        // Without evidence and preview there is nothing to unfold.
        Assert.DoesNotContain(Ids(view), id => id.Contains("Evidence-q", StringComparison.Ordinal) && Shown(view, id));
    });

    [Fact]
    [Trait("AC", "decision-card.full-format")]
    public void AnOpenEntry_ShowsItsPartsInOrder_WithTheEvidenceFolded() => WithBench(b =>
    {
        b.H.Read("w1", DetailHarness.Req(open:
        [
            new OpenView("fmt", "要匯出成哪一種格式？", ["CSV", "Excel"], "1", "倉庫只需要看清單。", "ExportService.cs:40", null, null, new Dictionary<string, string>
            {
                ["cause"] = "格式還沒定。",
                ["tradeoffs"] = "1. 優點：不用加套件。缺點：可能吃掉前面的 0。\n2. 優點：可以加篩選。缺點：要加套件。",
                ["if-wrong"] = "要重寫匯出。",
            }),
        ]), null);
        b.Page.SelectedTab = DetailTab.Spec;
        var view = Layout(b.Page);

        AssertInOrder(
            view,
            "InboxCardCause-w1-fmt", "InboxCardQuestion-w1-fmt", "InboxCardOption-w1-fmt-0", "InboxCardOption-w1-fmt-1", "InboxCardWhy-w1-fmt",
            "InboxCardIfWrong-w1-fmt", "InboxCardEvidence-w1-fmt");
        Assert.False(Shown(view, "InboxCardEvidenceText-w1-fmt"));

        Press(view, "InboxCardEvidence-w1-fmt");
        Assert.Contains("ExportService.cs:40", TextOf(view, "InboxCardEvidenceText-w1-fmt"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "decision-card.full-format")]
    public void APrCardWithACause_KeepsItsLink() => WithBench(b =>
    {
        const string Url = "https://github.com/o/r/pull/7";
        b.Ask("pr1", new AskedQuestion("PR", $"驗收都通過了。\nPR {Url} 合併了嗎？", new("已合併"), new("要再改")));
        var view = Layout(b.Page);

        Assert.Equal(7, b.Card.PrCard?.Number);
        Assert.Contains("驗收都通過了", TextOf(view, "DetailQuestionCause-pr1-0"), StringComparison.Ordinal);
        Assert.Equal($"PR {Url} 合併了嗎？", TextOf(view, "DetailQuestionText-pr1-0"));
        var link = Assert.Single(((TextBlock)Element(view, "DetailQuestionText-pr1-0")).Inlines.OfType<Hyperlink>());
        ((IInvokeProvider)ContentElementAutomationPeer.CreatePeerForElement(link).GetPattern(PatternInterface.Invoke)).Invoke();
        Assert.Equal([Url], b.Links.Opened);
    });

    [Fact]
    [Trait("AC", "decision-card.missing-fields")]
    public void AnOldQuestion_HasNoEmptyTitles() => WithBench(b =>
    {
        b.Ask("q", new AskedQuestion("範圍", "哪一種？", new("小", "只改一個檔案"), new("大", "改全部")));
        var view = Layout(b.Page);

        Assert.Contains("只改一個檔案", TextOf(view, "DetailQuestionOption-q-0-0"), StringComparison.Ordinal);
        foreach (var id in new[] { "Cause-q-0", "Why-q-0", "RecommendText-q-0", "Evidence-q-0", "Hint-q-0", "OptionPros-q-0-0", "OptionCons-q-0-0", "OptionEvidence-q-0-0" })
        {
            Assert.False(Shown(view, "DetailQuestion" + id), id + " shows without content.");
        }

        Assert.True(Shown(view, "DetailQuestionSendHint-q"));
    });

    [Fact]
    [Trait("AC", "decision-card.unknown-format")]
    public void WhatCannotBeRead_IsShownAsWritten_AndSaysSo() => WithBench(b =>
    {
        const string Mixed = "優點：快。補充說明。缺點：醜。";
        b.Ask("q", new AskedQuestion("範圍", "哪一種？", new("CSV", Mixed), new("Excel", "優點：好看。缺點：慢。")));
        b.H.Read("w1", DetailHarness.Req(open:
        [
            DetailHarness.Open("few") with { Fields = new Dictionary<string, string> { ["tradeoffs"] = "1. 優點：快。缺點：醜。" } },
            new OpenView("raw", null, [], null, null, null, null, null, new Dictionary<string, string> { ["note"] = "多久算離線？我傾向 30 秒" }),
        ]), null);
        var view = Layout(b.Page);

        Assert.Contains(Mixed, TextOf(view, "DetailQuestionOption-q-0-0"), StringComparison.Ordinal);
        Assert.Contains("優缺點的格式看不懂，選項說明照原文顯示。", TextOf(view, "DetailQuestionHint-q-0"), StringComparison.Ordinal);

        b.Page.SelectedTab = DetailTab.Spec;
        view.UpdateLayout();
        Assert.Contains("1. 優點：快。缺點：醜。", TextOf(view, "InboxCard-w1-few"), StringComparison.Ordinal);
        Assert.Contains("多久算離線？我傾向 30 秒", TextOf(view, "InboxCardRaw-w1-raw"), StringComparison.Ordinal);
        Assert.True(Shown(view, "InboxCardOther-w1-raw"));
    });

    [Fact]
    [Trait("AC", "decision-card.background")]
    public void TheBackground_ShowsThreeLines_AndUnfolds() => WithBench(b =>
    {
        b.Chat(new AssistantText(S, "第一行說明目前的狀況是什麼。\n第二行。\n第三行。\n第四行。\n第五行。"));
        b.Ask("q", Scope);
        var view = Layout(b.Page);

        var text = Element(view, "DetailQuestionBackground-q-0");
        var folded = text.ActualHeight;
        Assert.Contains("展開背景", TextOf(view, "DetailQuestionBackgroundToggle-q-0"), StringComparison.Ordinal);

        Press(view, "DetailQuestionBackgroundToggle-q-0");
        var unfolded = text.ActualHeight;
        Assert.Contains("收起背景", TextOf(view, "DetailQuestionBackgroundToggle-q-0"), StringComparison.Ordinal);
        Assert.InRange(folded / unfolded, 0.5, 0.7);

        Press(view, "DetailQuestionBackgroundToggle-q-0");
        Assert.Equal(folded, text.ActualHeight, 1.0);
    });

    [Fact]
    [Trait("AC", "decision-card.recommend-match")]
    public void ARecommendationThatFitsNoOption_IsShownUnderThem() => WithBench(b =>
    {
        b.H.Read("w1", DetailHarness.Req(open: [DetailHarness.Open("a", "Q?", ["CSV", "Excel"], "先用 CSV，之後再說")]), null);
        b.Page.SelectedTab = DetailTab.Spec;
        var view = Layout(b.Page);

        AssertInOrder(view, "InboxCardOption-w1-a-1", "InboxCardRecommendText-w1-a");
        Assert.Contains("先用 CSV，之後再說", TextOf(view, "InboxCardRecommendText-w1-a"), StringComparison.Ordinal);
        Assert.Contains("這段建議對不上任何一個選項，所以沒有標在選項上。", TextOf(view, "InboxCardRecommendText-w1-a"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "decision-card.preview")]
    public void ThePreview_IsFolded_AndShowsItsLines() => WithBench(b =>
    {
        const string Preview = "裝置   狀態\n────\nA      離線";
        b.Ask("q", new AskedQuestion("版面", "哪一種？", new("表格", "d", Preview), new("卡片", "d")));
        var view = Layout(b.Page);
        Assert.True(Shown(view, "DetailQuestionOptionEvidence-q-0-0"));
        Assert.False(Shown(view, "DetailQuestionOptionEvidence-q-0-1"));
        Assert.False(Shown(view, "DetailQuestionOptionPreview-q-0-0"));

        Press(view, "DetailQuestionOptionEvidence-q-0-0");

        Assert.Equal(Preview, TextOf(view, "DetailQuestionOptionPreview-q-0-0").ReplaceLineEndings("\n").TrimEnd('\n'));
        Assert.Empty(b.Agents.Answers);
        Assert.All(b.Card.Cards[0].Options, o => Assert.False(o.IsSelected));
    });

    [Fact]
    [Trait("AC", "decision-card.multi-index")]
    public void ThreeQuestions_HaveAnIndex() => WithBench(b =>
    {
        b.Ask("q", Scope, Limit, Notice);
        b.Card.Cards[0].Options[0].IsSelected = true;
        var view = Layout(b.Page);

        Assert.Contains("只更新一列", TextOf(view, "DetailQuestionIndex-q-0"), StringComparison.Ordinal);
        Assert.Contains("還沒回答", TextOf(view, "DetailQuestionIndex-q-1"), StringComparison.Ordinal);
        Assert.Contains("通知方式", TextOf(view, "DetailQuestionIndex-q-2"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "decision-card.countdown-pause")]
    public void ThePointerOnAnOption_DoesNotHoldTheCountdown() => WithBench(b =>
    {
        b.Ask("q", Scope);
        b.Card.Cards[0].Options[0].IsSelected = true;
        var view = Layout(b.Page);
        Assert.True(Shown(view, "DetailQuestionCountdown-q"));

        Element(view, "DetailQuestionOption-q-0-0").RaiseEvent(
            new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });

        Assert.False(b.Countdown.IsHeld);
        b.Pass(5.1);
        Assert.Single(b.Agents.Answers);
    });

    [Fact]
    [Trait("AC", "decision-card.spec-cards")]
    public void ALockedEntry_ListsTheNamesOfItsOptionsOnly() => WithBench(b =>
    {
        var fields = new Dictionary<string, string> { ["tradeoffs"] = "1. 優點：快。缺點：醜。\n2. 優點：好看。缺點：慢。" };
        b.H.Read("w1", DetailHarness.Req(open:
        [
            DetailHarness.Open("a", "Q?", ["CSV", "Excel"]) with { Fields = fields },
            DetailHarness.Open("b", "Q?", ["CSV", "Excel"], after: "a") with { Fields = fields },
        ]), null);
        b.Page.SelectedTab = DetailTab.Spec;
        var view = Layout(b.Page);

        Assert.True(Shown(view, "InboxCardOptionPros-w1-a-0"));
        Assert.False(Shown(view, "InboxCardOptionPros-w1-b-0"));
        Assert.Contains("CSV", TextOf(view, "InboxCard-w1-b"), StringComparison.Ordinal);
    });

    private static FrameworkElement Layout(WorkspaceDetailViewModel page)
    {
        var view = new WorkspaceDetailView { DataContext = page };
        view.Measure(new Size(900, 6000));
        view.Arrange(new Rect(0, 0, 900, 6000));
        view.UpdateLayout();
        return view;
    }

    private static void AssertInOrder(FrameworkElement view, params string[] ids)
    {
        var tops = ids.Select(id => Element(view, id).TransformToAncestor(view).Transform(new Point(0, 0)).Y).ToList();
        Assert.True(tops.Zip(tops.Skip(1)).All(t => t.First < t.Second), string.Join(", ", ids.Zip(tops)));
    }

    // Presses a button, a toggle or an expander the way UI Automation does.
    private static void Press(FrameworkElement view, string automationId)
    {
        var peer = UIElementAutomationPeer.CreatePeerForElement(Element(view, automationId));
        if (peer.GetPattern(PatternInterface.Toggle) is IToggleProvider toggle)
        {
            toggle.Toggle();
        }
        else if (peer.GetPattern(PatternInterface.ExpandCollapse) is IExpandCollapseProvider expander)
        {
            expander.Expand();
        }
        else
        {
            ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
        }

        // A button's peer raises its click later on the dispatcher.
        view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        view.UpdateLayout();
    }

    private static FrameworkElement Element(DependencyObject root, string automationId) =>
        Descendants(root).OfType<FrameworkElement>().FirstOrDefault(e => AutomationProperties.GetAutomationId(e) == automationId && IsDrawn(e))
        ?? throw new Xunit.Sdk.XunitException(automationId + " is not shown among " + string.Join(", ", Ids(root)));

    private static bool Shown(DependencyObject root, string automationId) =>
        Descendants(root).OfType<FrameworkElement>().Any(e => AutomationProperties.GetAutomationId(e) == automationId && IsDrawn(e));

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

    private static string TextOf(DependencyObject root, string automationId)
    {
        var element = Element(root, automationId);
        return string.Join("\n", Descendants(element).Prepend(element).OfType<TextBlock>().Where(IsDrawn)
            .Select(t => new TextRange(t.ContentStart, t.ContentEnd).Text));
    }

    private static List<string> Ids(DependencyObject root) =>
        [.. Descendants(root).Select(AutomationProperties.GetAutomationId).Where(id => !string.IsNullOrEmpty(id))];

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
