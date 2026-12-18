using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>A link made on entering the worktree reaches the screens that skip conversation-only inputs (link-on-enter).</summary>
public sealed class WorktreeLinkScreensTests
{
    private const string Root = @"C:\r";
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.FromHours(8));
    private static readonly Guid Chat = Guid.Parse("7a1c0000-0000-4000-8000-00000000f001");

    [Fact]
    [Trait("AC", "chats.link-on-enter")]
    public void TheEnterThatLinksTheChat_IsNotConversationOnly_AnotherEnterIs()
    {
        var hub = new ForgeHub(null);
        var events = new List<HubChangedEventArgs>();
        hub.Changed += (_, e) => events.Add(e);
        var w = new WorkspaceInfo("20261218-w", "W", "feat", "spec", "feat/w", Root + @"\.claude\worktrees\w", AgentActivity.Idle, null);
        hub.Apply(new RepositoryOpened(Root, Now));
        hub.Apply(new WorkspacesListed([w], Now));
        hub.Apply(new AgentSessionOpened(Chat, null, "chat-20261218-120000", Now) { IsChat = true, WorkingDirectory = Root });
        events.Clear();

        hub.Apply(new ChatEventReceived(new WorktreeEntered(Chat, w.Path), Now));
        hub.Apply(new ChatEventReceived(new AssistantText(Chat, "in the worktree"), Now));

        Assert.Equal([false, true], events.Select(e => e.IsConversationOnly));
    }
}
