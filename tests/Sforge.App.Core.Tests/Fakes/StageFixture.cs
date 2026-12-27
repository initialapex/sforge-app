using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>One workspace whose lead (session S1 of the app) starts agents, by the events that claude's stream gives.</summary>
public sealed class StageFixture
{
    public const string Id = "w1";

    private readonly AgentTalk _talk;

    /// <param name="sessions">The sessions that sforge list names; null for a CLI that names none.</param>
    /// <param name="hasLead">False when the app has no session of the workspace.</param>
    public StageFixture(IReadOnlyList<ListedSession>? sessions = null, bool hasLead = true)
    {
        _talk = new AgentTalk(S1, Hear, () => Time);
        Hub.Apply(new RepositoryOpened(Repo, Time));
        List(sessions);
        if (hasLead)
        {
            Hub.Apply(new AgentSessionOpened(S1, Id, Id + "-lead", Time));
            Hub.Apply(new MessageSent(S1, "go", Time));
        }
    }

    public ForgeHub Hub { get; } = new(null);

    public DateTimeOffset Time { get; private set; } = Now;

    public Transcript Lead => Hub.State.Transcripts[S1];

    public AgentStage Stage => StageAfter(AgentStage.DefaultQuietAfter);

    public AgentStage StageAfter(TimeSpan quietAfter) => AgentStage.Of(Hub.State, Hub.State.Workspaces.Single(), Time, quietAfter);

    /// <summary>The agent with this id; the test fails when the list has none or two.</summary>
    public StageAgent this[string id] => Assert.Single(Stage.Agents, a => a.Id == id);

    public void Pass(double minutes) => Time = Time.AddMinutes(minutes);

    public void List(IReadOnlyList<ListedSession>? sessions) =>
        Hub.Apply(new WorkspacesListed([Ws(Id, "implement") with { Sessions = sessions is null ? null : new ListedSessions(sessions) }], Time));

    public void Hear(ChatEvent e) => Hub.Apply(new ChatEventReceived(e, Time));

    public void Start(string id, string name, string task, string? parent = null, bool background = false) => _talk.Start(id, name, task, parent, background);

    public void Command(string id, string description, string? output = null) => _talk.Command(id, description, output);

    public void Say(string? id, string text) => _talk.Say(id, text);

    public void Tool(string? id, string call, string command) => _talk.Tool(id, call, command);

    public void Result(string? id, string call, string output) => _talk.Result(id, call, output);

    public void Wait(string id, string command) => _talk.Wait(id, command);

    public void End(string id, string status = "completed") => _talk.End(id, status);

    public void EndTurn() => _talk.EndTurn();

    public static JsonElement Json(object value) => AgentTalk.Json(value);
}
