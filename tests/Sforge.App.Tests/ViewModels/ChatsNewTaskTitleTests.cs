using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A new task's chat on the 對話 page is titled by its request, not by the forge command it starts with (force-task).</summary>
public sealed class ChatsNewTaskTitleTests : IDisposable
{
    private static readonly Guid P1 = Guid.Parse("a1000000-0000-0000-0000-0000000000f1");

    private readonly ChatHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "workspaces.new-task-send")]
    public void ANewTasksChat_IsTitledWithTheFirstLineOfItsRequest()
    {
        var page = new ChatsViewModel(_h.Hub, _h.Conversations, _h.Sessions, new FakeClaudeTranscripts(), new Localizer(AppLocale.TraditionalChinese), _h.Time);
        _h.Hub.Apply(new AgentSessionOpened(P1, null, "chat-a100", Now) { IsChat = true, IsNewTask = true, WorkingDirectory = Repo });
        _h.Hub.Apply(new MessageSent(P1, NewTaskPrompt.Compose("把 README 的標題改成中文\n第二行"), Now));

        Assert.Equal("把 README 的標題改成中文", Assert.Single(page.Rows).Title);
    }
}
