using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>
/// The model of the app's agents: a new one starts with the setting, one that runs is left alone, and an old
/// conversation keeps its own (agent-scope, resume-model, resume-argument).
/// </summary>
public sealed class AgentModelSessionsTests : IDisposable
{
    private const string OwnModel = "claude-haiku-5-5";
    private const string AfterClear = "0c2f4028-80db-493c-b3dd-51bcbd9b8abf";

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private static AgentModelSetting Setting(AgentModel model, IFileSystem? files = null)
    {
        var setting = new AgentModelSetting(new AppSettings(@"C:\data", files ?? new FakeFileSystem()));
        setting.Save(model);
        return setting;
    }

    // One answered turn of the running claude, which reports the model in its init line.
    private static void Turn(FakeClaudeSession claude, string? model, string? reportedId = null)
    {
        claude.Raise(new SessionInitialized(claude.SessionId, reportedId ?? claude.SessionId.ToString(), model));
        claude.Raise(new AssistantText(claude.SessionId, "ok"));
        claude.Raise(new TurnCompleted(claude.SessionId, "success", false, "ok", 0.1m, 0.1m));
    }

    private static Task EndAsync(FakeClaudeSession claude)
    {
        claude.Raise(new SessionEnded(claude.SessionId, false, 0, string.Empty));
        return claude.Completion;
    }

    [Fact]
    [Trait("AC", "agent-model.new-sessions")]
    public async Task APick_AppliesToTheNextAgents_AndLeavesTheRunningOneAlone()
    {
        var setting = Setting(AgentModel.Default);
        var f = new ConversationFixture(model: setting);
        await f.Conversations.StartChatAsync("one");
        var running = f.Claude;
        Assert.Null(running.Spec.Model);

        setting.Save(AgentModel.Sonnet);

        Assert.Same(running, Assert.Single(f.Launcher.Created));
        Assert.Equal(["one"], running.Sent);
        Assert.Equal(0, running.Stops);
        Assert.Equal(0, running.Interrupts);

        await f.Conversations.StartChatAsync("two");
        Assert.Equal("sonnet", f.Claude.Spec.Model);

        await f.Conversations.SendAsync(f.W.Id, "/sforge:forge");
        Assert.Equal("20261212-demo-lead", f.Claude.Spec.Name);
        Assert.Equal("sonnet", f.Claude.Spec.Model);

        setting.Save(AgentModel.Default);
        await f.Conversations.StartChatAsync("three");
        Assert.Equal(4, f.Launcher.Created.Count);
        Assert.Null(f.Claude.Spec.Model);
    }

    [Fact]
    [Trait("AC", "agent-model.resume")]
    public async Task AnEndedChat_ResumesWithTheModelItReportedLast()
    {
        var f = new ConversationFixture(model: Setting(AgentModel.Sonnet));
        var id = (await f.Conversations.StartChatAsync("one"))!.Value;
        Turn(f.Claude, OwnModel);
        await EndAsync(f.Claude);

        Assert.True(await f.Conversations.SendToSessionAsync(id, "two"));

        Assert.True(f.Claude.Spec.Resume);
        Assert.Equal(OwnModel, f.Claude.Spec.Model);
    }

    [Fact]
    [Trait("AC", "agent-model.resume")]
    public async Task AnEndedWorkspaceLead_ResumesWithTheModelItReportedLast()
    {
        var f = new ConversationFixture(model: Setting(AgentModel.Sonnet));
        await f.Conversations.SendAsync(f.W.Id, "one");
        Turn(f.Claude, OwnModel);
        await EndAsync(f.Claude);

        Assert.True(await f.Conversations.SendAsync(f.W.Id, "two"));

        Assert.True(f.Claude.Spec.Resume);
        Assert.Equal(OwnModel, f.Claude.Spec.Model);
    }

    [Fact]
    [Trait("AC", "agent-model.resume")]
    public async Task AfterClearWithoutANewAnswer_ItStillResumesWithItsModel()
    {
        var f = new ConversationFixture(model: Setting(AgentModel.Sonnet));
        var id = (await f.Conversations.StartChatAsync("one"))!.Value;
        Turn(f.Claude, OwnModel);
        await f.Conversations.SendToSessionAsync(id, "/clear");
        f.Claude.Raise(new SessionInitialized(id, AfterClear, OwnModel));
        f.Claude.Raise(new TurnCompleted(id, "success", false, string.Empty, 0m, null));
        await EndAsync(f.Claude);

        Assert.True(await f.Conversations.SendToSessionAsync(id, "two"));

        Assert.Equal(AfterClear, f.Claude.Spec.ResumeId);
        Assert.Equal(OwnModel, f.Claude.Spec.Model);
    }

    [Fact]
    [Trait("AC", "agent-model.resume")]
    public async Task WithoutAReportedModel_ItResumesWithoutOne()
    {
        var f = new ConversationFixture(model: Setting(AgentModel.Sonnet));
        var id = (await f.Conversations.StartChatAsync("one"))!.Value;
        Turn(f.Claude, null);
        await EndAsync(f.Claude);

        Assert.True(await f.Conversations.SendToSessionAsync(id, "two"));

        Assert.True(f.Claude.Spec.Resume);
        Assert.Null(f.Claude.Spec.Model);
    }

    [Fact]
    [Trait("AC", "agent-model.resume")]
    public async Task AConversationThatNeverAnswered_StartsOverWithTheSetting()
    {
        var setting = Setting(AgentModel.Haiku);
        var f = new ConversationFixture(model: setting);
        var id = (await f.Conversations.StartChatAsync("one"))!.Value;
        await EndAsync(f.Claude);
        setting.Save(AgentModel.Sonnet);

        Assert.True(await f.Conversations.SendToSessionAsync(id, "two"));

        Assert.False(f.Claude.Spec.Resume);
        Assert.Equal("sonnet", f.Claude.Spec.Model);
    }

    [Fact]
    [Trait("AC", "agent-model.resume")]
    public async Task AfterTheAppReopened_AnOldChatStillResumesWithItsModel()
    {
        var (first, history) = OpenApp(Setting(AgentModel.Haiku));
        var id = (await first.Sessions.StartChatAsync("one"))!.Value;
        Turn(first.Launcher.Created[^1], OwnModel);
        await EndAsync(first.Launcher.Created[^1]);
        await history.FlushAsync();
        history.Dispose();

        var (second, reopened) = OpenApp(Setting(AgentModel.Sonnet));
        await reopened.FlushAsync();
        Assert.True(await second.Sessions.SendToSessionAsync(id, "two"));

        var claude = Assert.Single(second.Launcher.Created);
        Assert.True(claude.Spec.Resume);
        Assert.Equal(OwnModel, claude.Spec.Model);
        await reopened.FlushAsync();
        reopened.Dispose();
    }

    [Fact]
    [Trait("AC", "agent-model.save-failed")]
    public async Task AFailedSave_KeepsTheOldModelForNewAgents()
    {
        var files = new BreakableFileSystem();
        var setting = Setting(AgentModel.Opus, files);
        var f = new ConversationFixture(model: setting);
        files.Broken = true;

        Assert.Throws<IOException>(() => setting.Save(AgentModel.Haiku));
        await f.Conversations.StartChatAsync("one");

        Assert.Equal(AgentModel.Opus, setting.Saved);
        Assert.Equal("opus", f.Claude.Spec.Model);
    }

    // The app over the history on disk, as one launch of it.
    private ((IConversations Sessions, FakeSessionLauncher Launcher) App, SessionHistory History) OpenApp(AgentModelSetting setting)
    {
        var hub = new ForgeHub(null);
        var time = new FakeTimeProvider(Now);
        var history = new SessionHistory(hub, _data, time);
        hub.Apply(new RepositoryOpened(Repo, Now));
        hub.Apply(new WorkspacesListed([Ws("20261212-other")], Now));
        var launcher = new FakeSessionLauncher();
        IConversations sessions = new AgentSessions(hub, launcher.Create, new FakePermissionEvents(), time, model: setting);
        sessions.Use(ConversationFixture.SforgeExe);
        return ((sessions, launcher), history);
    }

    // Keeps files in memory until it breaks; then every write throws.
    private sealed class BreakableFileSystem : IFileSystem
    {
        private readonly FakeFileSystem _files = new();

        public bool Broken { get; set; }

        public bool DirectoryExists(string path) => _files.DirectoryExists(path);

        public bool FileExists(string path) => _files.FileExists(path);

        public bool DirectoryHasEntries(string path) => _files.DirectoryHasEntries(path);

        public string? ReadAllText(string path) => _files.ReadAllText(path);

        public void WriteAllText(string path, string text)
        {
            if (Broken)
            {
                throw new IOException("denied");
            }

            _files.WriteAllText(path, text);
        }
    }
}
