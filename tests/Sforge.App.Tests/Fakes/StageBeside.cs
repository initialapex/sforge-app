using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Services;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// The block above an open detail page, as the window builds it: what the developer reads about the workspace, and the
/// button that leads to what waits.
/// </summary>
public sealed class StageBeside
{
    private readonly StageViewModel _stage;

    private StageBeside(StageViewModel stage) => _stage = stage;

    /// <summary>The state word, the sentence and the button (null without one).</summary>
    public (string State, string Text, string? Go) Says => (_stage.StateText, _stage.Text, _stage.GoText);

    public string Text => _stage.Text;

    /// <summary>Presses the button (status-go).</summary>
    public void Go()
    {
        Assert.NotNull(_stage.GoText);
        _stage.GoCommand.Execute(null);
    }

    public static StageBeside Of(
        WorkspaceDetailViewModel page, ForgeHub hub, TimeProvider time, IChatPanel? chat = null, AppLocale locale = AppLocale.TraditionalChinese, RightSide? right = null)
    {
        var localizer = new Localizer(locale);
        var conversations = new FakeConversations();
        if (right is null)
        {
            right = new RightSide();
            right.Open(RightSideKind.Content, new WaitAddress(hub.State.RepositoryPath!, page.WorkspaceId));
        }

        return new StageBeside(new StageViewModel(
            hub,
            right,
            page,
            chat ?? new FakeChatPanel(),
            new WaitDesk(hub, null, conversations, null, new RecordingFolderOpener(), localizer, time),
            new AppSettings(@"C:\data", new FakeFileSystem()),
            localizer,
            new FakeNotifications(),
            time,
            AgentStage.DefaultQuietAfter,
            new AgentActions(hub, new NoAgentTasks(), new FakeRoleStopper(), conversations, localizer, time)) { IsShown = true });
    }

    private sealed class NoAgentTasks : IAgentTasks
    {
        public Task StopTaskAsync(Guid sessionId, string taskId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
