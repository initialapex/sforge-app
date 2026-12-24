using System.Text.Json;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Tests.Permissions;

/// <summary>
/// The decision format of sforge (skills/forge/reference/decision-format.md) as the cards read it. The first texts are the
/// examples of that file.
/// </summary>
public sealed class DecisionFormatTests
{
    private const string ZhCause = "格式還沒定，這會決定要不要加新套件。不先定，匯出的測試寫不出來。";
    private const string ZhQuestion = "庫存清單要匯出成哪一種格式？";
    private const string ZhCsv = "優點：不用加套件；任何工具都能開。缺點：Excel 直接開可能把料號前面的 0 吃掉。";
    private const string ZhExcel = "優點：欄位型別不會跑掉；可以加篩選。缺點：要加一個 MIT 授權的套件。";
    private const string ZhWhy = "倉庫只需要看清單，不需要公式或格式。";
    private const string ZhIfWrong = "之後改成 Excel 要重寫匯出，但不影響其他功能。";
    private const string EnCause = "The format is open, and it decides whether we add a package. The export tests need it first.";
    private const string EnQuestion = "Which format is the stock list exported in?";
    private const string EnCsv = "Pros: no new package; every tool opens it. Cons: Excel may drop leading zeros of part numbers.";
    private const string EnExcel = "Pros: column types are kept; it can have filters. Cons: it needs a package with an MIT license.";
    private const string EnWhy = "The warehouse only reads the list and needs no formulas or formatting.";
    private const string EnIfWrong = "Changing to Excel later means a new export, but touches nothing else.";

    private static AskQuestion Ask(string question, params (string Label, string? Description)[] options) =>
        new("匯出格式", question, [.. options.Select(o => new AskOption(o.Label, o.Description))], false);

    private static OpenView Open(string? question, string[] options, string? recommend = null, string? why = null, params (string Name, string Value)[] fields) =>
        new("export-format", question, options, recommend, why, null, null, null, fields.ToDictionary(f => f.Name, f => f.Value));

    // The end of a sentence is not part of what the test compares.
    private static string? Bare(string? text) => text?.TrimEnd('。', '.');

    private static void AssertChinese(DecisionContent content)
    {
        Assert.Equal((ZhCause, ZhQuestion), (content.Cause, content.Question));
        Assert.Equal(["CSV", "Excel"], content.Options.Select(o => o.Label));
        Assert.Equal(["不用加套件", "任何工具都能開"], content.Options[0].Pros);
        Assert.Equal(["Excel 直接開可能把料號前面的 0 吃掉"], content.Options[0].Cons);
        Assert.Equal(["欄位型別不會跑掉", "可以加篩選"], content.Options[1].Pros);
        Assert.Equal(["要加一個 MIT 授權的套件"], content.Options[1].Cons);
        Assert.All(content.Options, o => Assert.Null(o.Description));
        Assert.Equal((0, Bare(ZhWhy)), (content.Recommended, Bare(content.Why)));
        Assert.Null(content.RecommendText);
        Assert.False(content.IsUnread);
    }

    private static void AssertEnglish(DecisionContent content, string why)
    {
        Assert.Equal((EnCause, EnQuestion), (content.Cause, content.Question));
        Assert.Equal(["no new package", "every tool opens it"], content.Options[0].Pros);
        Assert.Equal(["Excel may drop leading zeros of part numbers"], content.Options[0].Cons);
        Assert.Equal(["column types are kept", "it can have filters"], content.Options[1].Pros);
        Assert.Equal(["it needs a package with an MIT license"], content.Options[1].Cons);
        Assert.Equal((0, Bare(why)), (content.Recommended, Bare(content.Why)));
        Assert.False(content.IsUnread);
    }

    [Fact]
    [Trait("AC", "decision-card.full-format")]
    public void AChineseAsk_HasEveryPart()
    {
        var content = DecisionFormat.Of(Ask(ZhCause + "\n" + ZhQuestion, ("CSV", ZhCsv + "建議：" + ZhWhy), ("Excel", ZhExcel)));

        AssertChinese(content);
        Assert.Null(content.IfWrong);
    }

    [Fact]
    [Trait("AC", "decision-card.full-format")]
    public void AChineseOpenEntry_HasEveryPart()
    {
        var content = DecisionFormat.Of(Open(
            ZhQuestion, ["CSV", "Excel"], "1", ZhWhy, ("cause", ZhCause), ("tradeoffs", $"1. {ZhCsv}\n2. {ZhExcel}"), ("if-wrong", ZhIfWrong)));

        AssertChinese(content);
        Assert.Equal(Bare(ZhIfWrong), Bare(content.IfWrong));
        Assert.Null(content.RawTradeoffs);
    }

    [Fact]
    [Trait("AC", "decision-card.full-format")]
    public void AnEnglishAsk_HasEveryPart()
    {
        var content = DecisionFormat.Of(Ask(
            EnCause + "\n" + EnQuestion, ("CSV", EnCsv + " Recommended: the warehouse only reads the list."), ("Excel", EnExcel)));

        AssertEnglish(content, "the warehouse only reads the list.");
    }

    [Fact]
    [Trait("AC", "decision-card.full-format")]
    public void AnEnglishOpenEntry_HasEveryPart()
    {
        var content = DecisionFormat.Of(Open(
            EnQuestion, ["CSV", "Excel"], "1", EnWhy, ("cause", EnCause), ("tradeoffs", $"1. {EnCsv}\n2. {EnExcel}"), ("if-wrong", EnIfWrong)));

        AssertEnglish(content, EnWhy);
        Assert.Equal(Bare(EnIfWrong), Bare(content.IfWrong));
    }

    [Fact]
    [Trait("AC", "decision-card.missing-fields")]
    public void AnOldAsk_KeepsItsDescriptions_AndHasNothingElse()
    {
        var content = DecisionFormat.Of(Ask("Which scope?", ("小", "只改一個檔案"), ("大", null)));

        Assert.Equal((null, "Which scope?"), (content.Cause, content.Question));
        Assert.Equal(["只改一個檔案", null], content.Options.Select(o => o.Description));
        Assert.All(content.Options, o => Assert.Empty(o.Pros.Concat(o.Cons)));
        Assert.Equal((null, null, null), (content.Why, content.RecommendText, content.Evidence));
        Assert.Null(content.Recommended);
        Assert.False(content.IsUnread);
    }

    [Fact]
    [Trait("AC", "decision-card.missing-fields")]
    public void AnOldOpenEntry_KeepsItsRecommendationByName()
    {
        var content = DecisionFormat.Of(Open("要不要保留舊設定？", ["保留", "不保留"], "保留", "使用者會想找回來"));

        Assert.Equal((null, 0, "使用者會想找回來"), (content.Cause, content.Recommended, content.Why));
        Assert.All(content.Options, o => Assert.Empty(o.Pros.Concat(o.Cons)));
        Assert.Equal((null, null, null, false), (content.IfWrong, content.RawTradeoffs, content.Raw, content.IsUnread));
    }

    [Fact]
    [Trait("AC", "decision-card.unknown-format")]
    public void OtherTextBetweenTheParts_KeepsTheWholeDescription()
    {
        const string Mixed = "優點：不用加套件。這是我自己的補充。缺點：料號會壞。";

        var content = DecisionFormat.Of(Ask(ZhQuestion, ("CSV", Mixed), ("Excel", ZhExcel)));

        Assert.Equal(Mixed, content.Options[0].Description);
        Assert.Empty(content.Options[0].Pros.Concat(content.Options[0].Cons));
        Assert.Equal(["要加一個 MIT 授權的套件"], content.Options[1].Cons);
        Assert.True(content.IsUnread);
    }

    [Fact]
    [Trait("AC", "decision-card.unknown-format")]
    public void TradeoffsThatDoNotMatchTheOptions_StayAsWritten()
    {
        var tradeoffs = "1. " + ZhCsv;

        var content = DecisionFormat.Of(Open(ZhQuestion, ["CSV", "Excel"], fields: ("tradeoffs", tradeoffs)));

        Assert.Equal((tradeoffs, true), (content.RawTradeoffs, content.IsUnread));
        Assert.All(content.Options, o => Assert.Empty(o.Pros.Concat(o.Cons)));
    }

    [Fact]
    [Trait("AC", "decision-card.unknown-format")]
    public void AnEntryWithoutQuestionAndOptions_ShowsItsFieldsAsWritten()
    {
        var content = DecisionFormat.Of(Open(null, [], fields: ("note", "裝置多久沒回應算離線？我傾向 30 秒")));

        Assert.Contains("裝置多久沒回應算離線？我傾向 30 秒", content.Raw, StringComparison.Ordinal);
        Assert.Empty(content.Options);
    }

    [Theory]
    [Trait("AC", "decision-card.recommend-match")]
    [InlineData("CSV|Excel", "2", 1)]
    [InlineData("3|1", "1", 1)]
    [InlineData("CSV 檔|Excel", "CSV檔", 0)]
    [InlineData("CSV（純文字）|Excel", "CSV(純文字)", 0)]
    [InlineData("保留，並通知|不保留", "保留並通知。", 0)]
    public void ARecommendation_MarksTheOneOptionItMeans(string options, string recommend, int marked)
    {
        var content = DecisionFormat.Of(Open("Q?", options.Split('|'), recommend, "why"));

        Assert.Equal((marked, null), (content.Recommended, content.RecommendText));
    }

    [Theory]
    [Trait("AC", "decision-card.recommend-match")]
    [InlineData("A B|AB", "A  B。")]
    [InlineData("CSV|Excel", "先用 CSV，之後再說")]
    [InlineData("CSV|Excel", "3")]
    [InlineData("CSV|Excel", "0")]
    public void ARecommendationThatIsNotClear_MarksNone_AndStaysAsWritten(string options, string recommend)
    {
        var content = DecisionFormat.Of(Open("Q?", options.Split('|'), recommend, "why"));

        Assert.Null(content.Recommended);
        Assert.Equal(recommend, content.RecommendText);
    }

    [Theory]
    [Trait("AC", "decision-card.recommend-match")]
    [InlineData("Excel (Recommended)")]
    [InlineData("Excel（建議）")]
    public void AnOldLabelThatSaysRecommended_IsMarked_AndShownWithoutIt(string label)
    {
        var content = DecisionFormat.Of(Ask("Q?", ("CSV", "plain"), (label, "typed")));

        Assert.Equal(1, content.Recommended);
        Assert.Equal(("Excel", label), (content.Options[1].Label, content.Options[1].Original));
    }

    [Fact]
    [Trait("AC", "decision-card.recommend-match")]
    public void TwoOptionsThatAreRecommended_MarkNone_AndBothReasonsStay()
    {
        var content = DecisionFormat.Of(Ask("Q?", ("CSV", ZhCsv + "建議：比較快。"), ("Excel", ZhExcel + "建議：比較好看。")));

        Assert.Null(content.Recommended);
        Assert.Contains("比較快", content.RecommendText, StringComparison.Ordinal);
        Assert.Contains("比較好看", content.RecommendText, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "decision-card.preview")]
    public void ThePreviewOfAnOption_IsReadWithItsLineBreaks()
    {
        const string Input = """
            {"questions":[{"header":"版面","question":"哪一種？","options":[{"label":"表格","description":"d","preview":"裝置   狀態\n────\nA      離線"},{"label":"卡片","description":"d"}],"multiSelect":false}]}
            """;

        var question = Assert.Single(AskUserQuestion.Read("AskUserQuestion", JsonDocument.Parse(Input).RootElement)!);

        Assert.Equal(["裝置   狀態\n────\nA      離線", null], question.Options.Select(o => o.Preview));
        Assert.Equal(["裝置   狀態\n────\nA      離線", null], DecisionFormat.Of(question).Options.Select(o => o.Preview));
    }
}
