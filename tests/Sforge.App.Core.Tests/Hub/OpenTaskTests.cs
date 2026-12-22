using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>open_task: an agent of the app asks for a new task and the app starts its lead (tool-interface, spawn-repositories).</summary>
public sealed class OpenTaskTests
{
    private const string A = @"C:\work\app";
    private const string B = @"C:\work\cli";
    private const string OtherApp = @"C:\old\app";
    private const string Outside = @"C:\work\outside";
    private static readonly Guid Chat = Guid.Parse("c4a70000-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset T0 = InboxFixture.Now;

    private readonly ForgeHub _hub = new(null);
    private readonly FakeSessionLauncher _launcher = new();
    private readonly AgentSessions _sessions;

    public OpenTaskTests()
    {
        _sessions = new AgentSessions(_hub, _launcher.Create, new FakePermissionEvents(), new FakeTimeProvider(T0));
    }

    // The app is in A with the chat that asks; with more than one repository they are its open group.
    private void Open(params string[] group)
    {
        if (group.Length > 0)
        {
            _hub.Apply(new GroupOpened(group, T0));
        }

        _hub.Apply(new RepositoryOpened(A, T0));
        _sessions.Use(@"C:\tools\sforge.exe", A);
        _hub.Apply(new AgentSessionOpened(Chat, null, "chat-1", T0) { Repository = A, IsChat = true, WorkingDirectory = A });
    }

    private AgentSessionInfo SessionOf(Guid? id) => Assert.Single(_hub.State.Sessions, s => s.SessionId == id);

    [Fact]
    [Trait("AC", "open-task.same-repo")]
    public async Task WithoutARepository_EachCallStartsItsOwnLead_InTheChatsRepository()
    {
        Open();

        var first = await _sessions.OpenTaskAsync(Chat, "add file A", null);
        var second = await _sessions.OpenTaskAsync(Chat, "add file B", null);

        Assert.Equal((null, null), (first.Error, second.Error));
        Assert.Equal([first.SessionId, second.SessionId], _launcher.Created.Select(c => (Guid?)c.SessionId));
        Assert.NotEqual(first.SessionId, second.SessionId);
        Assert.All(_launcher.Created, c => Assert.Equal((A, true), (c.Spec.WorkingDirectory, c.Started)));
        Assert.Equal(
            [NewTaskPrompt.Compose("add file A"), NewTaskPrompt.Compose("add file B")],
            _launcher.Created.Select(c => Assert.Single(c.Sent)));
        Assert.All([first, second], r => Assert.Equal((true, true, (string?)null), (SessionOf(r.SessionId).IsNewTask, SessionOf(r.SessionId).IsChat, SessionOf(r.SessionId).WorkspaceId)));
    }

    [Fact]
    [Trait("AC", "open-task.same-repo")]
    public async Task TheChatsRepository_IsMeant_AlsoAfterTheDeveloperSwitchedToAnother()
    {
        Open(A, B);
        _hub.Apply(new RepositoryOpened(B, T0));

        var result = await _sessions.OpenTaskAsync(Chat, "add file A", null);

        Assert.Null(result.Error);
        Assert.Equal(A, Assert.Single(_launcher.Created).Spec.WorkingDirectory);
    }

    [Theory]
    [InlineData("cli")]
    [InlineData("CLI")]
    [InlineData(@"C:\work\cli")]
    [InlineData("c:/work/cli/")]
    [Trait("AC", "open-task.group-repo")]
    public async Task ARepositoryOfTheGroup_ByNameOrPath_GetsTheTask_AndTheAppStaysWhereItIs(string repository)
    {
        Open(A, B);

        var result = await _sessions.OpenTaskAsync(Chat, "add an option", repository);

        Assert.Null(result.Error);
        Assert.Equal(B, result.Repository);
        Assert.Equal(B, Assert.Single(_launcher.Created).Spec.WorkingDirectory);
        Assert.Equal(B, SessionOf(result.SessionId).Repository);
        Assert.Equal(A, _hub.State.RepositoryPath);
    }

    [Theory]
    [InlineData("outside")]
    [InlineData(Outside)]
    [InlineData("")]
    [Trait("AC", "open-task.refused")]
    public async Task ARepositoryOutsideTheGroup_IsRefused_AndNoClaudeStarts(string repository)
    {
        Open(A, B);

        var result = await _sessions.OpenTaskAsync(Chat, "add an option", repository);

        AssertRefused(result);
    }

    [Fact]
    [Trait("AC", "open-task.refused")]
    public async Task WithoutAGroup_OnlyTheChatsOwnRepository_IsAllowed()
    {
        Open();

        AssertRefused(await _sessions.OpenTaskAsync(Chat, "add an option", B));
    }

    [Fact]
    [Trait("AC", "open-task.refused")]
    public async Task ANameThatTwoRepositoriesHave_IsRefused_AndTheReasonNamesBothPaths()
    {
        Open(A, B, OtherApp);

        var result = await _sessions.OpenTaskAsync(Chat, "add an option", "app");

        AssertRefused(result);
        Assert.Contains(A, result.Error, StringComparison.Ordinal);
        Assert.Contains(OtherApp, result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \n ")]
    [Trait("AC", "open-task.refused")]
    public async Task ABlankRequest_IsRefused(string request)
    {
        Open();

        AssertRefused(await _sessions.OpenTaskAsync(Chat, request, null));
    }

    [Fact]
    [Trait("AC", "open-task.refused")]
    public async Task ASessionTheAppDidNotStart_IsRefused()
    {
        Open();

        AssertRefused(await _sessions.OpenTaskAsync(Guid.NewGuid(), "add an option", null));
    }

    [Fact]
    [Trait("AC", "open-task.start-failure")]
    public async Task AStartThatFails_SaysWhy_AndTheNextTaskStillOpens_AndTheFailedOneCanBeRetried()
    {
        Open();
        _launcher.StartError = new InvalidOperationException("claude was not found");
        var failed = await _sessions.OpenTaskAsync(Chat, "add file A", null);
        _launcher.StartError = null;

        var opened = await _sessions.OpenTaskAsync(Chat, "add file B", null);

        Assert.Null(failed.SessionId);
        Assert.Contains("claude was not found", failed.Error, StringComparison.Ordinal);
        Assert.Null(opened.Error);
        var row = Assert.Single(_hub.State.Sessions, s => s.State == AgentSessionState.Failed);
        Assert.True(row.IsNewTask);

        await _sessions.RestartAsync(row.SessionId);

        Assert.Equal(row.SessionId, _launcher.Created[^1].SessionId);
        Assert.Equal([NewTaskPrompt.Compose("add file A")], _launcher.Created[^1].Sent);
    }

    private void AssertRefused(OpenTaskResult result)
    {
        Assert.Null(result.SessionId);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.Empty(_launcher.Created);
    }
}
