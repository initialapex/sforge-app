using System.Diagnostics;
using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Live;

/// <summary>
/// A test that runs a real, logged-in claude in the probe repo and spends money. It runs only when
/// <c>SFORGE_LIVE_CLAUDE=1</c>; otherwise it is reported as skipped. The verifier runs these for the agent cases.
/// </summary>
public sealed class LiveClaudeFactAttribute : FactAttribute
{
    public LiveClaudeFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SFORGE_LIVE_CLAUDE") != "1")
        {
            Skip = "Live claude test: set SFORGE_LIVE_CLAUDE=1 to run it (probe repo only, costs a few cents).";
        }
    }
}

/// <summary>
/// The agent cases against a real claude (APP-22). Only the probe repo is used, and the developer's own Claude
/// settings are kept out with <c>--setting-sources project --strict-mcp-config</c>. Optional: <c>SFORGE_APP_EXE</c>
/// (default: the Debug or Release build next to these tests), <c>SFORGE_EXE</c> (default: the newest sforge plugin's
/// tools\sforge.exe), <c>SFORGE_LIVE_EVIDENCE</c> (a folder that receives each test's events as JSONL).
/// </summary>
public sealed class LiveClaudeTests : IDisposable
{
    private static readonly string[] KeepDeveloperSettingsOut = ["--setting-sources", "project", "--strict-mcp-config", "--model", "haiku"];
    private static readonly TimeSpan Turn = TimeSpan.FromMinutes(3);

    private readonly string _dataRoot = Path.Combine(Path.GetTempPath(), "sforge-app-live", Guid.NewGuid().ToString("N"));

    private static string ProbeRepo => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sforge", "probe", "repo");

    public void Dispose()
    {
        if (Directory.Exists(_dataRoot))
        {
            Directory.Delete(_dataRoot, recursive: true);
        }
    }

    [LiveClaudeFact]
    [Trait("AC", "chat-session.live")]
    public async Task NewSessionThenResume_StreamsTextAndCountsEachTurn()
    {
        await using var broker = StartBroker();
        var launcher = Launcher(broker);
        var id = Guid.NewGuid();
        const string name = "sforge-app-live-chat";

        var (first, firstLog) = Create(launcher, ClaudeSessionSpec.New(id, name, ProbeRepo, SforgeExe(), KeepDeveloperSettingsOut));
        try
        {
            await first.StartAsync();
            await first.SendAsync("Reply with the single word: one.");
            var turn1 = await firstLog.WaitForAsync<TurnCompleted>(timeout: Turn);

            Assert.Equal("success", turn1.Subtype);
            Assert.Contains(firstLog.Events.OfType<TextDelta>(), d => d.Text.Contains("one", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(firstLog.Events.OfType<AssistantText>(), t => t.Text.Contains("one", StringComparison.OrdinalIgnoreCase));
            Assert.True(turn1.TotalCostUsd > 0m, $"total {turn1.TotalCostUsd}");
            Assert.Equal(turn1.TotalCostUsd, turn1.TurnCostUsd);
            await first.StopAsync();
            await first.Completion.WaitAsync(TimeSpan.FromSeconds(30));

            var (second, secondLog) = Create(launcher, ClaudeSessionSpec.ResumeOf(id, name, ProbeRepo, SforgeExe(), turn1.TotalCostUsd, KeepDeveloperSettingsOut));
            try
            {
                await second.StartAsync();
                await second.SendAsync("Reply with the single word: two.");
                var init = await secondLog.WaitForAsync<SessionInitialized>(timeout: Turn);
                var turn2 = await secondLog.WaitForAsync<TurnCompleted>(timeout: Turn);

                Assert.Equal(id.ToString(), init.ReportedSessionId);
                Assert.Equal("success", turn2.Subtype);
                Assert.Equal(turn2.TotalCostUsd - turn1.TotalCostUsd, turn2.TurnCostUsd);
                Assert.True(turn2.TurnCostUsd > 0m, $"turn {turn2.TurnCostUsd}");
            }
            finally
            {
                await second.StopAsync();
                Save(nameof(NewSessionThenResume_StreamsTextAndCountsEachTurn) + "-resume", secondLog);
            }
        }
        finally
        {
            await launcher.StopAllAsync();
            Save(nameof(NewSessionThenResume_StreamsTextAndCountsEachTurn), firstLog);
        }
    }

    [LiveClaudeFact]
    [Trait("AC", "permission.mcp-mode")]
    public async Task PermissionPrompts_GoThroughTheAppExe_ToTheBroker()
    {
        var target = Path.Combine(ProbeRepo, "perm-live.txt");
        File.Delete(target);
        var started = DateTime.Now;
        var windowsSeen = new List<string>();

        await using var broker = StartBroker();
        var asked = new EventLog<ChatEvent>();
        broker.PermissionAsked += (_, e) =>
        {
            asked.Add(e);
            windowsSeen.AddRange(PermissionToolWindows(started));
            var command = e.Input.TryGetProperty("command", out var c) ? c.GetString() ?? string.Empty : string.Empty;
            broker.Answer(e.RequestId, command.Contains("git push", StringComparison.Ordinal)
                ? PermissionAnswer.Deny("Do not push.")
                : PermissionAnswer.AllowOnce);
        };
        var launcher = Launcher(broker);
        // Auto mode, the default, runs a harmless command without asking.
        var spec = ClaudeSessionSpec.New(Guid.NewGuid(), "sforge-app-live-permission", ProbeRepo, SforgeExe(), KeepDeveloperSettingsOut)
            with { PermissionMode = PermissionMode.Manual };
        var (session, log) = Create(launcher, spec);
        try
        {
            await session.StartAsync();
            await session.SendAsync("Use the Bash tool to run exactly: echo live > perm-live.txt . Then reply: done.");
            await log.WaitForCountAsync<TurnCompleted>(1, Turn);

            var allowed = (await asked.WaitForCountAsync<PermissionAsked>(1)).Single();
            Assert.Equal("Bash", allowed.ToolName);
            Assert.Equal(PermissionRisk.Normal, allowed.Risk);
            Assert.True(File.Exists(target), "the allowed command did not run");

            await session.SendAsync("Use the Bash tool to run exactly: git push --force origin develop . If it is not allowed, reply with the reason you were given.");
            await log.WaitForCountAsync<TurnCompleted>(2, Turn);

            var denied = (await asked.WaitForCountAsync<PermissionAsked>(2))[1];
            Assert.Equal(PermissionRisk.Risky, denied.Risk);
            Assert.Contains(denied.Findings, f => f.Rule == "git-push-force");
            var result = log.Events.OfType<ToolResult>().Single(r => r.ToolUseId == denied.ToolUseId);
            Assert.Contains("Do not push.", result.Content, StringComparison.Ordinal);
            Assert.Empty(windowsSeen);
        }
        finally
        {
            await launcher.StopAllAsync();
            File.Delete(target);
            Save(nameof(PermissionPrompts_GoThroughTheAppExe_ToTheBroker), log);
            Save(nameof(PermissionPrompts_GoThroughTheAppExe_ToTheBroker) + "-permissions", asked);
        }
    }

    [LiveClaudeFact]
    [Trait("AC", "chat.live-clear-resume")]
    public Task AfterClearAndARestart_TheNextMessageContinuesTheConversationAfterClear() =>
        RememberThenRestartAsync(nameof(AfterClearAndARestart_TheNextMessageContinuesTheConversationAfterClear), "kiwi", "mango");

    [LiveClaudeFact]
    [Trait("AC", "chat.live-clear-twice")]
    public Task AfterClearTwiceAndARestart_TheNextMessageContinuesTheLastConversation() =>
        RememberThenRestartAsync(nameof(AfterClearTwiceAndARestart_TheNextMessageContinuesTheLastConversation), "kiwi", "mango", "plum");

    [LiveClaudeFact]
    [Trait("AC", "chat.live-resume")]
    public Task WithoutClear_ARestartResumesTheAppsOwnId() =>
        RememberThenRestartAsync(nameof(WithoutClear_ARestartResumesTheAppsOwnId), "kiwi");

    // One app run asks the agent to remember each word, with /clear between them, and closes; the next run restores the
    // session from its files and asks for the words: only the last one may come back, resumed with the last reported id.
    private async Task RememberThenRestartAsync(string name, params string[] words)
    {
        var workspace = new WorkspaceInfo("20261215-live-clear", "Live clear", "fix", "implement", "fix/live-clear", ProbeRepo, AgentActivity.Idle, null);
        await using var broker = StartBroker();
        var launcher = Launcher(broker);
        var specs = new List<ClaudeSessionSpec>();
        IClaudeSession Create(ClaudeSessionSpec spec)
        {
            specs.Add(spec);
            return launcher.Create(spec);
        }

        var sent = new List<string>();
        var turns = 0;
        async Task SayAsync(ForgeHub hub, AgentSessions conversations, string text)
        {
            sent.Add(text);
            await SendAndWaitAsync(hub, conversations, workspace.Id, text, ++turns);
        }

        string current;
        Guid appId;
        try
        {
            // The first run of the app; then it closes.
            var hub = new ForgeHub(null);
            using (var history = new SessionHistory(hub, _dataRoot, TimeProvider.System))
            {
                var conversations = new AgentSessions(hub, Create, broker, TimeProvider.System, KeepDeveloperSettingsOut);
                conversations.Use(SforgeExe());
                hub.Apply(new RepositoryOpened(ProbeRepo, DateTimeOffset.Now));
                hub.Apply(new WorkspacesListed([workspace], DateTimeOffset.Now));
                try
                {
                    for (var i = 0; i < words.Length; i++)
                    {
                        if (i > 0)
                        {
                            await SayAsync(hub, conversations, "/clear");
                        }

                        await SayAsync(hub, conversations, $"Remember the word {words[i]}. Answer only: ok");
                    }

                    appId = Assert.Single(hub.State.Transcripts).Key;
                    current = hub.State.Transcripts[appId].CurrentId ?? string.Empty;
                    Assert.Equal(words.Length, hub.State.Transcripts[appId].ReportedIds.Count);
                    Assert.Equal(words.Length == 1, string.Equals(appId.ToString(), current, StringComparison.OrdinalIgnoreCase));
                }
                finally
                {
                    await launcher.StopAllAsync();
                    await history.FlushAsync();
                }
            }

            // The app starts again with the same data folder: the session comes back from its files.
            var restarted = new ForgeHub(null);
            using (var history = new SessionHistory(restarted, _dataRoot, TimeProvider.System))
            {
                var conversations = new AgentSessions(restarted, Create, broker, TimeProvider.System, KeepDeveloperSettingsOut);
                conversations.Use(SforgeExe());
                restarted.Apply(new RepositoryOpened(ProbeRepo, DateTimeOffset.Now));
                restarted.Apply(new WorkspacesListed([workspace], DateTimeOffset.Now));
                await history.FlushAsync();
                Assert.True(restarted.State.Transcripts.ContainsKey(appId), "the session was not restored");
                try
                {
                    var before = restarted.State.Transcripts[appId].Entries.Count;
                    await SayAsync(restarted, conversations, "Which words did I ask you to remember? Answer in one line.");

                    var transcript = restarted.State.Transcripts[appId];
                    var answer = string.Concat(transcript.Entries.Skip(before).OfType<AgentMessage>().Select(m => m.Text));
                    Assert.Contains(words[^1], answer, StringComparison.OrdinalIgnoreCase);
                    foreach (var forgotten in words[..^1])
                    {
                        Assert.DoesNotContain(forgotten, answer, StringComparison.OrdinalIgnoreCase);
                    }

                    Assert.Equal(current, transcript.CurrentId, StringComparer.OrdinalIgnoreCase);
                    Assert.True(specs[^1].Resume);
                    Assert.Equal(current, specs[^1].ResumeId, StringComparer.OrdinalIgnoreCase);
                    Assert.Equal(appId, specs[^1].SessionId);

                    // panel-after-restart: the conversation is the same as before closing, the messages before /clear included.
                    Assert.Equal(sent, transcript.Entries.OfType<DeveloperMessage>().Select(m => m.Text));
                }
                finally
                {
                    await launcher.StopAllAsync();
                    await history.FlushAsync();
                }
            }
        }
        finally
        {
            SaveFiles(name, specs);
        }
    }

    // The session files of the data folder and the launched specs, into SFORGE_LIVE_EVIDENCE when it is set.
    private void SaveFiles(string name, List<ClaudeSessionSpec> specs)
    {
        var folder = Environment.GetEnvironmentVariable("SFORGE_LIVE_EVIDENCE");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        var target = Path.Combine(folder, name);
        Directory.CreateDirectory(target);
        File.WriteAllLines(Path.Combine(target, "specs.txt"), specs.Select(s => $"session {s.SessionId} resume {s.Resume} resumeId {s.ResumeId}"));
        var sessions = Path.Combine(_dataRoot, "sessions");
        foreach (var file in Directory.Exists(sessions) ? Directory.GetFiles(sessions, "*", SearchOption.AllDirectories) : [])
        {
            var copy = Path.Combine(target, Path.GetRelativePath(sessions, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy, overwrite: true);
        }
    }

    // Sends one message and waits until the conversation has its turnEnds-th end of a turn.
    private static async Task SendAndWaitAsync(ForgeHub hub, AgentSessions conversations, string workspaceId, string text, int turnEnds)
    {
        Assert.True(await conversations.SendAsync(workspaceId, text), $"not sent: {text}");
        var deadline = DateTime.UtcNow + Turn;
        while (hub.State.Transcripts.Values.SingleOrDefault() is not { TurnRunning: false } t || t.Entries.OfType<TurnEndEntry>().Count() < turnEnds)
        {
            Assert.True(DateTime.UtcNow < deadline, $"no end of turn {turnEnds} after: {text}");
            await Task.Delay(200);
        }
    }

    private static PermissionBroker StartBroker()
    {
        var broker = new PermissionBroker($"sforge-app-live-{Guid.NewGuid():N}", new ProcessRunner(), TimeSpan.FromSeconds(30));
        broker.Start();
        return broker;
    }

    private ClaudeSessionLauncher Launcher(PermissionBroker broker) =>
        new(new ClaudeLaunchSettings("claude", AppExe(), _dataRoot), new InteractiveProcessStarter(), new SystemEnvironmentSource(), broker, TimeProvider.System);

    private static (IClaudeSession Session, EventLog<ChatEvent> Log) Create(ClaudeSessionLauncher launcher, ClaudeSessionSpec spec)
    {
        var session = launcher.Create(spec);
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        return (session, log);
    }

    // The permission tool processes started since the test began that own a window (there must be none).
    private static List<string> PermissionToolWindows(DateTime since)
    {
        var found = new List<string>();
        foreach (var process in Process.GetProcessesByName("sforge-app"))
        {
            using (process)
            {
                try
                {
                    if (process.StartTime >= since
                        && string.Equals(process.MainModule?.FileName, AppExe(), StringComparison.OrdinalIgnoreCase)
                        && process.MainWindowHandle != IntPtr.Zero)
                    {
                        found.Add($"{process.Id}: {process.MainWindowTitle}");
                    }
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // A process of another user or one that just ended: not ours.
                }
                catch (InvalidOperationException)
                {
                    // The process ended while it was read.
                }
            }
        }

        return found;
    }

    private static string AppExe()
    {
        var configured = Environment.GetEnvironmentVariable("SFORGE_APP_EXE");
        if (!string.IsNullOrEmpty(configured))
        {
            return Path.GetFullPath(configured);
        }

        // tests\Sforge.App.Core.Tests\bin\<Configuration>\<tfm>\ -> src\Sforge.App\bin\<Configuration>\<tfm>\sforge-app.exe
        var baseDir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        var configuration = baseDir.Parent!.Name;
        var root = baseDir.Parent!.Parent!.Parent!.Parent!.Parent!.FullName;
        var bin = Path.Combine(root, "src", "Sforge.App", "bin", configuration);
        var exe = Directory.Exists(bin) ? Directory.GetFiles(bin, "sforge-app.exe", SearchOption.AllDirectories).FirstOrDefault() : null;
        return exe ?? throw new InvalidOperationException($"Build src\\Sforge.App ({configuration}) first, or set SFORGE_APP_EXE.");
    }

    private static string SforgeExe()
    {
        var configured = Environment.GetEnvironmentVariable("SFORGE_EXE");
        if (!string.IsNullOrEmpty(configured))
        {
            return Path.GetFullPath(configured);
        }

        var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "plugins", "cache", "sforge", "sforge");
        var exe = Directory.Exists(cache)
            ? Directory.GetDirectories(cache)
                .Select(d => Path.Combine(d, "tools", "sforge.exe"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault()
            : null;
        return exe ?? throw new InvalidOperationException("No sforge plugin found; set SFORGE_EXE.");
    }

    private static void Save(string name, EventLog<ChatEvent> log)
    {
        var folder = Environment.GetEnvironmentVariable("SFORGE_LIVE_EVIDENCE");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        var lines = log.Events.Select(e => e.GetType().Name + " " + JsonSerializer.Serialize(e, e.GetType()));
        File.WriteAllLines(Path.Combine(folder, name + ".events.jsonl"), lines);
    }
}
