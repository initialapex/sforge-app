using Sforge.App.Core.Cli;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Tests.Permissions;

/// <summary>What the tolerant reader does with texts that are nearly in the decision format.</summary>
public sealed class DecisionFormatEdgeTests
{
    private static DecisionContent Ask(params string?[] descriptions) =>
        DecisionFormat.Of(new AskQuestion("h", "Q?", [.. descriptions.Select((d, i) => new AskOption("o" + i, d))], false));

    private static DecisionContent Open(string[] options, string? recommend = null, string? tradeoffs = null) =>
        DecisionFormat.Of(new OpenView("a", "Q?", options, recommend, null, null, null, null,
            tradeoffs is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["tradeoffs"] = tradeoffs }));

    [Theory]
    [InlineData("這個做法的優點：很快")]
    [InlineData("It has no pros: none")]
    public void ASentenceWithTheWordInIt_IsAPlainDescription(string text)
    {
        var content = Ask(text);

        Assert.Equal((text, false), (content.Options[0].Description, content.IsUnread));
    }

    [Theory]
    [InlineData("缺點：慢。優點：快。")]
    [InlineData("優點：快 缺點：慢。")]
    [InlineData("優點：。缺點：慢。")]
    [InlineData("優點：快。優點：小。")]
    [InlineData("優點：快。建議：因為快。缺點：慢。")]
    [InlineData("Pros: fast. But slow to build. Cons: big.")]
    public void PartsThatAreNotInTheirOrder_KeepTheWholeText(string text)
    {
        var content = Ask(text);

        Assert.Equal((text, true), (content.Options[0].Description, content.IsUnread));
        Assert.Null(content.Recommended);
    }

    [Fact]
    public void AMarkInsideAWord_DoesNotEndAnEnglishPart()
    {
        var option = Ask("Pros: 3.5 times faster; App.xaml stays. Cons: needs .NET 10").Options[0];

        Assert.Equal(["3.5 times faster", "App.xaml stays"], option.Pros);
        Assert.Equal(["needs .NET 10"], option.Cons);
    }

    [Fact]
    public void AReasonOfTwoSentences_StaysWhole()
    {
        var content = Ask("優點：快。缺點：醜。建議：比較快。之後也能換。", "優點：好看。");

        Assert.Equal((0, "比較快。之後也能換。"), (content.Recommended, content.Why));
    }

    [Theory]
    [InlineData("C#", 1)]
    [InlineData("C", 0)]
    public void ANameThatIsWrittenTheSame_WinsOverOneThatOnlyLooksLikeIt(string recommend, int marked) =>
        Assert.Equal(marked, Open(["C", "C#"], recommend).Recommended);

    [Theory]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("。")]
    public void WhatIsNoPlainNumber_IsNoPlace(string recommend)
    {
        var content = Open(["A", "B"], recommend);

        Assert.Equal((null, recommend), (content.Recommended, content.RecommendText));
    }

    [Fact]
    public void Tradeoffs_GoToTheOptionOfTheirNumber()
    {
        var content = Open(["A", "B"], tradeoffs: "2. 優點：二。\n1. 優點：一。");

        Assert.Equal(["一", "二"], content.Options.Select(o => o.Pros[0]));
    }

    [Theory]
    [InlineData("1. 優點：一。\n1. 優點：二。")]
    [InlineData("優點：一。\n優點：二。")]
    [InlineData("1. 優點：一。\n3. 優點：三。")]
    public void TradeoffsWithoutOneNumberPerOption_StayAsWritten(string tradeoffs) =>
        Assert.Equal((tradeoffs, true), (Open(["A", "B"], tradeoffs: tradeoffs).RawTradeoffs, Open(["A", "B"], tradeoffs: tradeoffs).IsUnread));

    // The format has no recommendation in a tradeoff: it must not disappear.
    [Fact]
    public void ARecommendationInATradeoff_KeepsTheLineAsWritten()
    {
        var content = Open(["A", "B"], tradeoffs: "1. 優點：一。建議：因為。\n2. 優點：二。");

        Assert.Equal(("優點：一。建議：因為。", true), (content.Options[0].Description, content.IsUnread));
        Assert.Equal(["二"], content.Options[1].Pros);
    }
}
