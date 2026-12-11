using Sforge.App.Core.Bridge;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>看記錄 of a failed session opens its conversation (entry-points decision).</summary>
public sealed class InboxOpenConversationTests
{
    [Fact]
    [Trait("AC", "inbox.open-conversation")]
    public async Task ShowLog_OpensTheConversationAtItsEnd_AndRestartStillRestarts()
    {
        var hub = new InboxHub().Sections();
        var chat = new FakeChatPanel();
        var sessions = new FakeAgentSessions();
        var page = new InboxViewModel(
            hub.Hub, sessions, new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(),
            new Localizer(AppLocale.TraditionalChinese), TimeProvider.System, chat);
        var failed = Assert.Single(page.Sections.SelectMany(s => s.Items).OfType<FailedItemViewModel>());
        Assert.Equal("看記錄", failed.LogLabel);

        failed.ShowLogCommand.Execute(null);

        Assert.Equal([(InboxHub.W2.Id, ChatFocus.End)], chat.Shown);
        Assert.Contains(failed, page.Sections.SelectMany(s => s.Items));

        await failed.RestartCommand.ExecuteAsync(null);
        Assert.Equal([InboxHub.S2], sessions.Restarts);
    }
}
