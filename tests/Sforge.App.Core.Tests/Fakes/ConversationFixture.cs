using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>A hub with one listed workspace and the app's conversations over fake claude sessions.</summary>
public sealed class ConversationFixture
{
    public const string SforgeExe = @"C:\tools\sforge.exe";

    public ConversationFixture(IReadOnlyList<string>? extraArguments = null, AgentActivity activity = AgentActivity.Idle, IPermissionModeStore? modes = null, ISforgeFinder? sforge = null, AgentModelSetting? model = null)
    {
        W = InboxFixture.Ws("20261212-demo", "implement", activity, activity == AgentActivity.Idle ? null : InboxFixture.Now);
        Hub.Apply(new RepositoryOpened(InboxFixture.Repo, InboxFixture.Now));
        Hub.Apply(new WorkspacesListed([W], InboxFixture.Now));
        var sessions = new AgentSessions(Hub, Launcher.Create, Permissions, Time, extraArguments, modes, sforge, model: model);
        Sessions = sessions;
        Conversations = sessions;
        Conversations.Use(SforgeExe);
    }

    public WorkspaceInfo W { get; }

    public ForgeHub Hub { get; } = new(null);

    public FakeTimeProvider Time { get; } = new(InboxFixture.Now);

    public FakeSessionLauncher Launcher { get; } = new();

    public FakePermissionEvents Permissions { get; } = new();

    public IAgentSessions Sessions { get; }

    public IConversations Conversations { get; }

    /// <summary>The last session claude was started for.</summary>
    public FakeClaudeSession Claude => Launcher.Created[^1];

    /// <summary>claude's init line, a short answer, and the end of the turn.</summary>
    public void Answer(decimal totalCost = 0.5m)
    {
        Claude.Raise(new SessionInitialized(Claude.SessionId, Claude.SessionId.ToString(), "haiku"));
        Claude.Raise(new AssistantText(Claude.SessionId, "ok"));
        Claude.Raise(new TurnCompleted(Claude.SessionId, "success", false, "ok", totalCost, totalCost));
    }

    /// <summary>An answered turn, then claude ends on its own with exit code 1.</summary>
    public Task AnswerAndEndAsync(decimal totalCost = 0.5m)
    {
        Answer(totalCost);
        Claude.Raise(new SessionEnded(Claude.SessionId, false, 1, "boom"));
        return Claude.Completion;
    }
}

/// <summary>The app's settings as far as the default permission mode goes: <see cref="Mode"/> is what is saved.</summary>
public sealed class FakePermissionModeStore(PermissionMode mode = PermissionMode.Auto) : IPermissionModeStore
{
    public PermissionMode Mode { get; set; } = mode;

    /// <summary>The modes saved, in order.</summary>
    public List<PermissionMode> Saved { get; } = [];

    public PermissionMode LoadPermissionMode() => Mode;

    public void SavePermissionMode(PermissionMode mode)
    {
        Saved.Add(mode);
        Mode = mode;
    }
}

/// <summary>Stands for the search for sforge.exe: <see cref="Path"/> is what it finds; null finds none.</summary>
public sealed class FakeSforgeFinder(string? path) : ISforgeFinder
{
    public const string NotFound = "no sforge.exe";

    public string? Path { get; set; } = path;

    /// <summary>The path the app knew at each search, in order.</summary>
    public List<string> Known { get; } = [];

    public Task<string> FindAsync(string known, string folder, CancellationToken cancellationToken = default)
    {
        Known.Add(known);
        return Path is { } found ? Task.FromResult(found) : Task.FromException<string>(new SforgeNotFoundException(NotFound));
    }
}
