using System.Windows.Documents;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;

namespace Sforge.App.Tests.Views;

/// <summary>What an agent said, in the lines and the folded card that show only a part of it, has no markdown marks.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class SummaryMarksTests
{
    private const string Report = "估時如下：\n| 項目 | 天數 |\n|------|------|\n| 解碼器 | 2 |\n| CLI 入口 | 1 |";

    private readonly StopHarness _s = new();

    private WorkspaceDetailViewModel Stopped(string text)
    {
        _s.Workspace(DetailHarness.Req());
        _s.Hub.Apply(new MessageSent(StopHarness.S1, "go", _s.H.Time.GetUtcNow()));
        _s.Hub.Apply(new ChatEventReceived(new AssistantText(StopHarness.S1, text), _s.H.Time.GetUtcNow()));
        _s.Hub.Apply(new ChatEventReceived(new TurnCompleted(StopHarness.S1, "success", false, text, 0.1m, 0.1m), _s.H.Time.GetUtcNow()));
        var page = DetailLayout.Create(_s, AppLocale.TraditionalChinese);
        page.Open(StopHarness.Id);
        return page;
    }

    private (string Text, List<Inline> Inlines) Folded(string text)
    {
        var view = DetailLayout.Show(Stopped(text), DetailLayout.Default);
        var block = Assert.IsType<System.Windows.Controls.TextBlock>(DetailLayout.Element(view, "DetailPausedText"));
        return (OneCardBench.TextOf(block).ReplaceLineEndings("\n"), [.. block.Inlines]);
    }

    [Fact]
    [Trait("AC", "summary-marks.last-line")]
    public void TheListRowOfAStoppedAgent_HasTheCellsOfTheLastRow() => AppResources.Run(() =>
    {
        Stopped(Report);
        Assert.Equal("CLI 入口 · 1", _s.H.Row().LastText);
    });

    [Fact]
    [Trait("AC", "summary-marks.last-line")]
    public void TheFigureOfAWorkingAgent_SaysTheCellsOfTheLastRow() => StageScene.Run((b, s) =>
    {
        s.Say(null, Report);
        Assert.Equal("CLI 入口 · 1", Assert.Single(b.Figures, f => f.Id == "lead").Speech);
    });

    [Fact]
    [Trait("AC", "summary-marks.first-line")]
    public void TheStateOfAStoppedLead_QuotesItsFirstParagraphWithoutPipes() => AppResources.Run(() =>
    {
        var says = _s.H.Stage(Stopped(Report)).Says.Text;
        Assert.Contains("CLI 入口 · 1", says, StringComparison.Ordinal);
        Assert.DoesNotContain("|", says, StringComparison.Ordinal);
        Assert.DoesNotContain("--", says, StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "summary-marks.folded-code")]
    public void ATextBelowACutCodeBlock_ShowsBoldAndLinks() => AppResources.Run(() =>
    {
        var (text, inlines) = Folded("先執行：\n\n```\nsforge list\n```\n**完成後**看[說明](https://example.com/help)。\n要我繼續嗎？");
        Assert.Equal("… 完成後看說明。\n要我繼續嗎？", text);
        Assert.Single(inlines.OfType<Bold>());
        Assert.Single(inlines.OfType<Hyperlink>());
    });

    [Theory]
    [InlineData("Run:\n\n```sh\none\n**two**\n```\nIt **works**.", "… **two**\n\nIt works.")]
    [InlineData("Run:\n\n~~~~\none\n**two**\n~~~\nthree", "… **two**\n~~~\nthree")]
    [InlineData("10. Run:\n    ```\n    one\n    **two**\n    ```\n**Then** go.", "…     **two**\n\nThen go.")]
    [Trait("AC", "summary-marks.folded-code")]
    public void TheCodeOfACutBlock_StaysAsWritten(string text, string folded) => AppResources.Run(() => Assert.Equal(folded, Folded(text).Text));

    [Theory]
    [InlineData("10. Run:\n    ```\n    **one**\n    ```", "…     **one**")]
    [InlineData("Run:\n- ```\n  **one**\n  ```", "… • **one**")]
    public void ABlockThatIsAllThere_ShowsItsCodeWithoutTheFence(string text, string folded) => AppResources.Run(() => Assert.Equal(folded, Folded(text).Text));
}
