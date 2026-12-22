using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.InboxHub;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A PR / MR card on the workshop's 概要 opens its page and stays unanswered; no other question has the link.</summary>
public sealed class DetailPrLinkTests
{
    private const string PrUrl = "https://github.com/o/r/pull/41";
    private const string MrUrl = "https://gitlab.example.com/g/p/-/merge_requests/7";

    private readonly DetailHarness _h = new();
    private readonly InboxHub _fixture = new();
    private readonly FakeLinkOpener _links = new();

    private List<QuestionItemViewModel> Cards(params PermissionAsked[] prompts)
    {
        _fixture.OpenRepository();
        _fixture.List(W6);
        _fixture.Read(W6);
        _fixture.Hub.Apply(new AgentSessionOpened(S1, W6.Id, W6.Id + "-lead", Now));
        foreach (var prompt in prompts)
        {
            _fixture.Hub.Apply(new PermissionRequested(prompt, Now));
        }

        var page = new WorkspaceDetailViewModel(
            _fixture.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.TraditionalChinese), _h.Time, null,
            null, null, _h.Notifications, null, null, null, _links, sessions: _h.Sessions);
        page.Open(W6.Id);
        return [.. page.AgentCards.Cast<QuestionItemViewModel>()];
    }

    [Theory]
    [Trait("AC", "inbox.pr-link")]
    [InlineData("PR", PrUrl, "開啟 PR #41 ↗", "在 GitHub 合併後不用回來點：app 看到合併，會替你選「已合併，結案」。")]
    [InlineData("MR", MrUrl, "開啟 MR !7 ↗", "在 GitLab 合併後不用回來點：app 看到合併，會替你選「已合併，結案」。")]
    public void TheCard_OpensItsPage_AndStaysUnanswered(string header, string url, string button, string note)
    {
        var item = Assert.Single(Cards(Card(S1, "r", header, $"Open: {url}. Merged?", "已合併，結案", "要再改")));

        Assert.Equal(button, item.OpenPrText);
        Assert.Equal(note, item.AutoNoteText);
        Assert.Equal(url, item.Cards[0].Link?.Url);

        item.OpenPrCommand.Execute(null);

        Assert.Equal([url], _links.Opened);
        Assert.Empty(_h.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "inbox.pr-link-only-pr")]
    public void AmongAllQuestions_OnlyThePrCardHasTheLink()
    {
        var items = Cards(
            PrCardAsk(S1, "pr"),
            Card(S1, "plain", "範圍", $"See {PrUrl} first?", "小", "大"),
            Card(S1, "merge", "Merge", "Merge it now?", "合併", "先不要"),
            Card(S1, "no-url", "PR", "Is it merged?", "已合併，結案", "要再改"));

        Assert.Equal(4, items.Count);
        Assert.Equal(["pr"], items.Where(i => i.OpenPrText is not null).Select(i => i.RequestId));
        Assert.Equal(["pr"], items.Where(i => i.AutoNoteText is not null).Select(i => i.RequestId));
        Assert.Equal(["pr"], items.Where(i => i.Cards[0].Link is not null).Select(i => i.RequestId));
    }
}
