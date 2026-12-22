using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.InboxHub;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A PR / MR card in the inbox opens its page as the workshop's does (inbox-parts), and is answered as before.</summary>
public sealed class InboxPrLinkTests
{
    private const string PrUrl = "https://github.com/o/r/pull/41";
    private const string MrUrl = "https://gitlab.example.com/g/p/-/merge_requests/7";

    private readonly InboxHub _fixture = new();
    private readonly FakeAgentSessions _sessions = new();
    private readonly FakeLinkOpener _links = new();

    private InboxViewModel Page(params PermissionAsked[] prompts)
    {
        _fixture.OpenRepository();
        _fixture.List(W6);
        _fixture.Read(W6);
        _fixture.Hub.Apply(new AgentSessionOpened(S1, W6.Id, W6.Id + "-lead", Now));
        foreach (var prompt in prompts)
        {
            _fixture.Hub.Apply(new PermissionRequested(prompt, Now));
        }

        return new InboxViewModel(
            _fixture.Hub, _sessions, new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(),
            new Localizer(AppLocale.TraditionalChinese), new FakeTimeProvider(Now), new FakeChatPanel(), links: _links);
    }

    private static QuestionItemViewModel Item(InboxViewModel page, string requestId) =>
        page.Sections.SelectMany(s => s.Items).OfType<QuestionItemViewModel>().Single(q => q.RequestId == requestId);

    [Theory]
    [Trait("AC", "inbox.pr-link")]
    [InlineData("PR", PrUrl, "開啟 PR #41 ↗", "在 GitHub 合併後不用回來點：app 看到合併，會替你選「已合併，結案」。")]
    [InlineData("MR", MrUrl, "開啟 MR !7 ↗", "在 GitLab 合併後不用回來點：app 看到合併，會替你選「已合併，結案」。")]
    public void TheCard_OpensItsPage_AndStaysUnanswered(string header, string url, string button, string note)
    {
        var item = Item(Page(Card(S1, "r", header, $"Open: {url}. Merged?", "已合併，結案", "要再改")), "r");

        Assert.Equal(button, item.OpenPrText);
        Assert.Equal(note, item.AutoNoteText);
        Assert.Equal(url, item.Cards[0].Link?.Url);

        item.OpenPrCommand.Execute(null);

        Assert.Equal([url], _links.Opened);
        Assert.Empty(_sessions.Answers);
    }

    [Fact]
    [Trait("AC", "inbox.pr-link-only-pr")]
    public void AmongAllQuestions_OnlyThePrCardHasTheLink()
    {
        var page = Page(
            PrCardAsk(S1, "pr"),
            Card(S1, "plain", "範圍", $"See {PrUrl} first?", "小", "大"),
            Card(S1, "merge", "Merge", "Merge it now?", "合併", "先不要"),
            Card(S1, "no-url", "PR", "Is it merged?", "已合併，結案", "要再改"));

        var items = page.Sections.SelectMany(s => s.Items).OfType<QuestionItemViewModel>().ToList();

        Assert.Equal(4, items.Count);
        Assert.Equal(["pr"], items.Where(i => i.OpenPrText is not null).Select(i => i.RequestId));
        Assert.Equal(["pr"], items.Where(i => i.AutoNoteText is not null).Select(i => i.RequestId));
        Assert.Equal(["pr"], items.Where(i => i.Cards[0].Link is not null).Select(i => i.RequestId));
    }

    [Fact]
    [Trait("AC", "inbox.pr-answer-unchanged")]
    public void AnOption_IsSentOnlyWithSend_AlsoAfterThePageWasOpened()
    {
        var item = Item(Page(PrCardAsk(S1, "pr")), "pr");
        item.OpenPrCommand.Execute(null);
        Assert.Equal([PrUrl], _links.Opened);

        item.Cards[0].Options[0].IsSelected = true;

        Assert.Empty(_sessions.Answers);
        Assert.True(item.ShowsSend);
        Assert.True(item.SendCommand.CanExecute(null));

        item.SendCommand.Execute(null);

        var (requestId, answer) = Assert.Single(_sessions.Answers);
        Assert.Equal("pr", requestId);
        Assert.Equal(new Dictionary<string, string> { [PrQuestion] = "已合併，結案" }, answer.Answers);
    }
}
