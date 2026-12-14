using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.InboxHub;

namespace Sforge.App.Tests.ViewModels;

/// <summary>不用處理 on the card of a failed agent (failure-handled decision).</summary>
public sealed class FailedCardDismissTests
{
    private readonly FakeAgentSessions _sessions = new();
    private readonly InboxHub _fixture = new InboxHub().Sections();

    private InboxViewModel Create(AppLocale locale) => new(
        _fixture.Hub, _sessions, new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(), new Localizer(locale), new FakeTimeProvider(Now));

    private static IEnumerable<FailedItemViewModel> Failed(InboxViewModel page) =>
        page.Sections.SelectMany(s => s.Items).OfType<FailedItemViewModel>();

    [Fact]
    [Trait("AC", "inbox.failure-dismissed")]
    public void Dismiss_TakesTheCardAway_AndStartsNothing()
    {
        var page = Create(AppLocale.TraditionalChinese);
        var card = Assert.Single(Failed(page));
        Assert.Equal("不用處理", card.DismissLabel);

        card.DismissCommand.Execute(null);

        Assert.Empty(Failed(page));
        Assert.Equal(SessionActivity.Idle, WorkspaceSessions.ActivityOf(_fixture.Hub.State, W2.Id));
        Assert.Empty(_sessions.Restarts);
    }

    [Fact]
    [Trait("AC", "inbox.failure-dismissed")]
    public void Label_InEnglish() =>
        Assert.Equal("Dismiss", Assert.Single(Failed(Create(AppLocale.English))).DismissLabel);
}
