using Sforge.App.Core.Chat;
using Sforge.App.Core.Notes;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Live;

/// <summary>
/// The note sorter against a real, logged-in claude (note-sorter.live). It runs only when <c>SFORGE_LIVE_CLAUDE=1</c>,
/// in a temporary notes folder, with <c>--strict-mcp-config</c> on top of the sorter's own arguments. Optional:
/// <c>SFORGE_APP_EXE</c> (default: the Debug or Release build next to these tests).
/// </summary>
public sealed class LiveNoteSorterTests : IDisposable
{
    private static readonly TimeSpan Sort = ClaudeNoteSorter.Limit + TimeSpan.FromSeconds(30);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-live-notes", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [LiveClaudeFact]
    [Trait("AC", "note-sorter.live")]
    public async Task ANoteAboutTheNotesPage_IsSortedToSforgeApp_ForUnderFiveCents()
    {
        await using var broker = new PermissionBroker($"sforge-app-live-{Guid.NewGuid():N}", new ProcessRunner(), TimeSpan.FromSeconds(30));
        broker.Start();
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", AppExe(), Path.Combine(_root, "data")),
            new InteractiveProcessStarter(),
            new SystemEnvironmentSource(),
            broker,
            TimeProvider.System);
        // In the app the store writes the note before it is sorted, so the notes folder exists; here nothing wrote it.
        var notes = Directory.CreateDirectory(Path.Combine(_root, "notes")).FullName;
        var log = new EventLog<ChatEvent>();
        var sorter = new ClaudeNoteSorter(
            spec =>
            {
                var session = launcher.Create(spec);
                session.EventReceived += (_, e) => log.Add(e);
                return session;
            },
            notes,
            TimeProvider.System,
            ["--strict-mcp-config"]);

        try
        {
            var answer = await sorter.SortAsync("sforge-app 的筆記頁要加搜尋", ["sforge-app", "sforge-cli"]).WaitAsync(Sort);

            Assert.NotNull(answer);
            Assert.Equal("sforge-app", answer.Project);
            Assert.Contains(answer.Category, NoteCategories.All);
            Assert.False(string.IsNullOrWhiteSpace(answer.Text));
            var turn = Assert.Single(log.Events.OfType<TurnCompleted>());
            Assert.True(turn.TotalCostUsd < 0.05m, $"cost {turn.TotalCostUsd} USD");
        }
        finally
        {
            await launcher.StopAllAsync();
        }
    }

    // tests\Sforge.App.Core.Tests\bin\<Configuration>\<tfm>\ -> src\Sforge.App\bin\<Configuration>\<tfm>\sforge-app.exe
    // (the MCP server every session of the launcher names, even one without tools).
    private static string AppExe()
    {
        var configured = Environment.GetEnvironmentVariable("SFORGE_APP_EXE");
        if (!string.IsNullOrEmpty(configured))
        {
            return Path.GetFullPath(configured);
        }

        var baseDir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        var configuration = baseDir.Parent!.Name;
        var root = baseDir.Parent!.Parent!.Parent!.Parent!.Parent!.FullName;
        var bin = Path.Combine(root, "src", "Sforge.App", "bin", configuration);
        var exe = Directory.Exists(bin) ? Directory.GetFiles(bin, "sforge-app.exe", SearchOption.AllDirectories).FirstOrDefault() : null;
        return exe ?? throw new InvalidOperationException($"Build src\\Sforge.App ({configuration}) first, or set SFORGE_APP_EXE.");
    }
}
