using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>Every agent the app starts gets the copies its folder's group has, and starts without them when they fail.</summary>
public sealed class AgentSessionsReferencesTests
{
    private static readonly ReferenceCopy Cli = new("cli", @"C:\work\cli", @"C:\data\references\cli-1", "origin/develop", "abc1234");

    private readonly ForgeHub _hub = new(null);
    private readonly FakeSessionLauncher _launcher = new();
    private readonly Source _source = new();
    private readonly AgentSessions _sessions;
    private readonly WorkspaceInfo _w = InboxFixture.Ws("20261219-x", "implement");

    public AgentSessionsReferencesTests()
    {
        _hub.Apply(new RepositoryOpened(InboxFixture.Repo, InboxFixture.Now));
        _hub.Apply(new WorkspacesListed([_w], InboxFixture.Now));
        _sessions = new AgentSessions(
            _hub, _launcher.Create, new FakePermissionEvents(), new FakeTimeProvider(InboxFixture.Now), references: _source);
        _sessions.Use(ConversationFixture.SforgeExe);
    }

    [Theory]
    [InlineData("chat")]
    [InlineData("task")]
    [InlineData("issue")]
    [InlineData("workspace")]
    [Trait("AC", "references.which")]
    public async Task EveryStart_GetsTheCopiesOfItsFolder(string start)
    {
        _ = start switch
        {
            "chat" => await _sessions.StartChatAsync("hi") is not null,
            "task" => await _sessions.StartNewTaskAsync("hi") is not null,
            "issue" => await _sessions.StartIssueTaskAsync(1, "x") is not null,
            _ => await _sessions.SendAsync(_w.Id, "hi"),
        };

        Assert.Equal([Cli], Assert.Single(_launcher.Created).Spec.References);
        Assert.Equal([start == "workspace" ? _w.Path : InboxFixture.Repo], _source.Asked);
    }

    [Fact]
    [Trait("AC", "references.which")]
    public async Task ARestart_GetsTheCopiesOfNow()
    {
        await _sessions.SendAsync(_w.Id, "hi");
        var first = _launcher.Created[0];
        Assert.Equal([Cli], first.Spec.References);
        first.Raise(new SessionEnded(first.SessionId, false, 1, "boom"));
        _source.Copies = [];

        await _sessions.RestartAsync(first.SessionId);

        Assert.Empty(_launcher.Created[^1].Spec.References);
    }

    [Fact]
    [Trait("AC", "references.which")]
    public async Task WhenTheCopiesFail_TheAgentStartsWithoutThem()
    {
        _source.Failure = new IOException("disk full");

        Assert.NotNull(await _sessions.StartChatAsync("hi"));

        Assert.Equal([InboxFixture.Repo], _source.Asked);
        Assert.Empty(_launcher.Created[0].Spec.References);
        Assert.Equal(["hi"], _launcher.Created[0].Sent);
    }

    // Preparing the copies may take seconds; the developer may switch to another repository meanwhile.
    [Fact]
    [Trait("AC", "group-hub.same-id")]
    public async Task ASwitchWhileTheCopiesArePrepared_DoesNotMoveTheSession()
    {
        _source.Gate = new TaskCompletionSource();
        var start = _sessions.StartChatAsync("hi");
        _hub.Apply(new RepositoryOpened(@"C:\work\other", InboxFixture.Now));
        _source.Gate.SetResult();
        await start;

        Assert.Equal(InboxFixture.Repo, Assert.Single(_hub.State.Sessions).Repository);
    }

    private sealed class Source : IReferenceSource
    {
        public List<string> Asked { get; } = [];

        public IReadOnlyList<ReferenceCopy> Copies { get; set; } = [Cli];

        public Exception? Failure { get; set; }

        public TaskCompletionSource? Gate { get; set; }

        public async Task<IReadOnlyList<ReferenceCopy>> ForAsync(string workingDirectory, CancellationToken cancellationToken = default)
        {
            Asked.Add(workingDirectory);
            if (Gate is { } gate)
            {
                await gate.Task;
            }

            return Failure is { } failure ? throw failure : Copies;
        }
    }
}
