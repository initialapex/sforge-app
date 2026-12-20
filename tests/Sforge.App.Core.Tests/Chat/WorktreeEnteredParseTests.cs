using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>
/// The worktree a session entered comes from claude's stream-json (link-on-enter decision): EnterWorktree's
/// <c>tool_use_result.worktreePath</c> on a lead's user line, and the <c>cwd</c> of the <c>system init</c> line.
/// </summary>
public sealed class WorktreeEnteredParseTests : IDisposable
{
    private const string Main = @"C:\r";
    private const string Pipe = "sforge-app-permission-779";
    private const string Entered = @"C:\r\.claude\worktrees\w";
    private const string LeadEntered = @"C:\r\.claude\worktrees\lead";

    private static readonly Guid U = Guid.Parse("7a1c0000-0000-4000-8000-00000000e001");

    // The line claude 2.1.348 printed for an EnterWorktree call of the lead (trimmed).
    private const string LeadLine = """{"type":"user","message":{"role":"user","content":[{"type":"tool_result","content":"Entered worktree at C:\\r\\.claude\\worktrees\\w","tool_use_id":"toolu_01"}]},"parent_tool_use_id":null,"session_id":"7a1c0000-0000-4000-8000-00000000e001","tool_use_result":{"worktreePath":"C:\\r\\.claude\\worktrees\\w","worktreeBranch":"feat/w","message":"Entered worktree at C:\\r\\.claude\\worktrees\\w"}}""";

    // The same call of the lead, into another worktree: the one entry the lead's call gives after a line that gives none.
    private const string LaterLeadLine = """{"type":"user","message":{"role":"user","content":[{"type":"tool_result","content":"Entered worktree at C:\\r\\.claude\\worktrees\\lead","tool_use_id":"toolu_09"}]},"parent_tool_use_id":null,"session_id":"7a1c0000-0000-4000-8000-00000000e001","tool_use_result":{"worktreePath":"C:\\r\\.claude\\worktrees\\lead","worktreeBranch":"feat/lead","message":"Entered worktree at C:\\r\\.claude\\worktrees\\lead"}}""";

    // A subagent's EnterWorktree: the line names the Agent call it belongs to.
    private const string SubagentLine = """{"type":"user","message":{"role":"user","content":[{"type":"tool_result","content":"Entered worktree at C:\\r\\.claude\\worktrees\\w","tool_use_id":"toolu_02"}]},"parent_tool_use_id":"toolu_agent","session_id":"7a1c0000-0000-4000-8000-00000000e001","tool_use_result":{"worktreePath":"C:\\r\\.claude\\worktrees\\w","worktreeBranch":"feat/w","message":"Entered worktree at C:\\r\\.claude\\worktrees\\w"}}""";

    // A tool result that failed.
    private const string ErrorLine = """{"type":"user","message":{"role":"user","content":[{"type":"tool_result","content":"Error: could not enter the worktree","is_error":true,"tool_use_id":"toolu_03"}]},"parent_tool_use_id":null,"session_id":"7a1c0000-0000-4000-8000-00000000e001","tool_use_result":{"worktreePath":"C:\\r\\.claude\\worktrees\\w","message":"Error: could not enter the worktree"}}""";

    // A result of another tool: its tool_use_result has no worktreePath.
    private const string BashLine = """{"type":"user","message":{"role":"user","content":[{"type":"tool_result","content":"C:\\r\\.claude\\worktrees\\w","is_error":false,"tool_use_id":"toolu_04"}]},"parent_tool_use_id":null,"session_id":"7a1c0000-0000-4000-8000-00000000e001","tool_use_result":{"stdout":"C:\\r\\.claude\\worktrees\\w","stderr":"","interrupted":false}}""";

    private readonly string _dataRoot = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly FakePermissionRegistry _permissions = new(Pipe);
    private readonly FakeEnvironmentSource _environment = new(
        ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: true), ClaudeProcessEnvironmentTests.RegistryNames);

    public void Dispose()
    {
        if (Directory.Exists(_dataRoot))
        {
            Directory.Delete(_dataRoot, recursive: true);
        }
    }

    // The events the session raised for the lines, until claude ended.
    private async Task<IReadOnlyList<ChatEvent>> EventsOf(params string[] lines)
    {
        var starter = new FakeInteractiveProcessStarter();
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app\sforge-app.exe", _dataRoot), starter, _environment, _permissions, TimeProvider.System);
        var session = launcher.Create(ClaudeSessionSpec.New(U, "chat-20261218-120000", Main, @"C:\tools\sforge.exe"));
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        await session.StartAsync();
        foreach (var line in lines)
        {
            starter.Last.Emit(line);
        }

        starter.Last.Exit(0);
        await log.WaitForAsync<SessionEnded>();
        return log.Events;
    }

    [Fact]
    [Trait("AC", "chats.enter-parse")]
    public async Task TheLeadsEnterWorktreeResult_RaisesWorktreeEntered_WithItsPath()
    {
        var events = await EventsOf(LeadLine);

        Assert.Equal(new WorktreeEntered(U, Entered), Assert.Single(events.OfType<WorktreeEntered>()));
    }

    [Fact]
    [Trait("AC", "chats.enter-parse")]
    public async Task ASubagentsEnterWorktreeResult_RaisesNone()
    {
        var events = await EventsOf(SubagentLine, LaterLeadLine);

        Assert.Equal(new WorktreeEntered(U, LeadEntered), Assert.Single(events.OfType<WorktreeEntered>()));
    }

    [Fact]
    [Trait("AC", "chats.enter-parse")]
    public async Task AnErrorResult_RaisesNone()
    {
        var events = await EventsOf(ErrorLine, LaterLeadLine);

        Assert.Equal(new WorktreeEntered(U, LeadEntered), Assert.Single(events.OfType<WorktreeEntered>()));
    }

    [Fact]
    [Trait("AC", "chats.enter-parse")]
    public async Task AResultWithoutWorktreePath_RaisesNone()
    {
        var events = await EventsOf(BashLine, LaterLeadLine);

        Assert.Equal(new WorktreeEntered(U, LeadEntered), Assert.Single(events.OfType<WorktreeEntered>()));
    }
}
