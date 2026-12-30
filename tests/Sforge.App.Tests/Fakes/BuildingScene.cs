using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Views.Stage;

namespace Sforge.App.Tests.Fakes;

/// <summary>A new task whose workspace is not there yet, shown beside the workspace list, with the animations on.</summary>
public sealed class BuildingScene
{
    /// <summary>The workspace that the task gets.</summary>
    public const string Id = "w9";

    private readonly AppBench _b;

    private BuildingScene(AppBench b, Guid session)
    {
        (_b, Session) = (b, session);
        Talk = new AgentTalk(session, Hear, b.Time.GetUtcNow);
    }

    public Guid Session { get; }

    /// <summary>What the lead's claude says.</summary>
    public AgentTalk Talk { get; }

    /// <summary>The house as it is drawn now; null without one.</summary>
    internal HouseState? House => HouseOf(_b);

    /// <param name="works">The workspaces that are there already.</param>
    public static void Run(Action<AppBench, BuildingScene> test, bool isMotionOn = true, params BenchWork[] works) => AppBench.Alone(
        b =>
        {
            b.Put(AppBench.A, works);
            b.Motion.AnimationsEnabled = isMotionOn;
        },
        b =>
        {
            var session = Guid.NewGuid();
            b.Hub.Apply(new AgentSessionOpened(session, null, "chat", b.Time.GetUtcNow()) { Repository = AppBench.A, IsChat = true, IsNewTask = true, WorkingDirectory = AppBench.A });
            b.Hub.Apply(new MessageSent(session, NewTaskPrompt.Compose("Add a dark mode"), b.Time.GetUtcNow()));
            ViewHost.Drain();
            b.Click("NavWorkspaces");
            b.Click($"PendingTitle-{session:D}");
            b.WaitFor("status-text");
            test(b, new BuildingScene(b, session));
        });

    internal static HouseState? HouseOf(AppBench b) => Assert.IsType<StageFigure>(b["agent-lead"]).House;

    public void Hear(ChatEvent e)
    {
        _b.Hub.Apply(new ChatEventReceived(e, _b.Time.GetUtcNow()));
        ViewHost.Drain();
    }

    /// <summary>The lead's workspace is there.</summary>
    public void Finish() => _b.Link(AppBench.A, Session, Id);

    public void AskPermission(string requestId)
    {
        Talk.Tool(null, "tool-" + requestId, "git fetch");
        var input = AgentTalk.Json(new { command = "git fetch" });
        _b.Hub.Apply(new PermissionRequested(new PermissionAsked(Session, requestId, "Bash", "tool-" + requestId, input, PermissionRisk.Normal, [], null), _b.Time.GetUtcNow()));
        ViewHost.Drain();
    }

    public void Resolve(string requestId)
    {
        _b.Hub.Apply(new PermissionResolved(requestId, _b.Time.GetUtcNow()));
        ViewHost.Drain();
    }
}
