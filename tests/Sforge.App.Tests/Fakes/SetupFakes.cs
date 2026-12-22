using Sforge.App.Core.Cli;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.Tests.Fakes;

/// <summary>Answers checks from a queue per call (the last answer repeats) and describes folders from a table.</summary>
public sealed class FakeSforgeService : ISforgeService
{
    private readonly Queue<CheckOutcome> _checks = new();
    private CheckOutcome? _last;

    public List<string> Checked { get; } = [];

    public Dictionary<string, FolderBadge> Badges { get; } = new(StringComparer.OrdinalIgnoreCase);

    public FakeSforgeService Then(DoctorReport report) => Then(Doctor.Outcome(report));

    public FakeSforgeService Then(CheckOutcome outcome)
    {
        _checks.Enqueue(outcome);
        return this;
    }

    public Task<CheckOutcome> CheckAsync(string folder, CancellationToken cancellationToken = default)
    {
        Checked.Add(folder);
        if (_checks.Count > 0)
        {
            _last = _checks.Dequeue();
        }

        return Task.FromResult(_last ?? throw new InvalidOperationException("No check answer queued."));
    }

    public Task<FolderBadge> DescribeAsync(string folder, CancellationToken cancellationToken = default) =>
        Task.FromResult(Badges.TryGetValue(folder, out var badge) ? badge : new FolderBadge(false, null));
}

/// <summary>Records the commands it is asked to run; a test may hold the run open with <see cref="Gate"/>.</summary>
public sealed class FakeCommandRunner : ICommandRunner
{
    public List<(IReadOnlyList<string> Commands, string? WorkingDirectory)> Runs { get; } = [];

    public CommandOutcome Outcome { get; set; } = new(true, "done");

    public TaskCompletionSource? Gate { get; set; }

    public async Task<CommandOutcome> RunAsync(IReadOnlyList<string> commands, string? workingDirectory, CancellationToken cancellationToken = default)
    {
        Runs.Add((commands, workingDirectory));
        if (Gate is not null)
        {
            await Gate.Task;
        }

        return Outcome;
    }
}

public sealed class FakeTerminalLauncher : ITerminalLauncher
{
    public List<(IReadOnlyList<string> Commands, string? WorkingDirectory)> Opened { get; } = [];

    public void Open(IReadOnlyList<string> commands, string? workingDirectory) => Opened.Add((commands, workingDirectory));
}

public sealed class FakeClipboard : IClipboardService
{
    public string? Text { get; private set; }

    /// <summary>How many writes worked.</summary>
    public int Writes { get; private set; }

    /// <summary>True: Windows refuses the write, as when another program holds the clipboard.</summary>
    public bool Refuses { get; set; }

    public bool TrySetText(string text)
    {
        if (Refuses)
        {
            return false;
        }

        Text = text;
        Writes++;
        return true;
    }
}

public sealed class FakeFolderPicker : IFolderPicker
{
    public string? Answer { get; set; }

    public List<string> Titles { get; } = [];

    public string? PickFolder(string title)
    {
        Titles.Add(title);
        return Answer;
    }
}

/// <summary>Folders and files that exist only in memory.</summary>
public sealed class FakeFileSystem : IFileSystem
{
    public HashSet<string> Directories { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool DirectoryExists(string path) => Directories.Contains(path);

    public bool FileExists(string path) => Files.ContainsKey(path);

    public bool DirectoryHasEntries(string path)
    {
        var prefix = path.TrimEnd('\\') + "\\";
        return Directories.Contains(path)
            && (Directories.Any(d => d.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                || Files.Keys.Any(f => f.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
    }

    public string? ReadAllText(string path) => Files.TryGetValue(path, out var text) ? text : null;

    public void WriteAllText(string path, string text) => Files[path] = text;
}

/// <summary>Builds doctor reports the way <c>sforge doctor --json</c> 0.3.0-alpha1 shapes them.</summary>
public static class Doctor
{
    public static DoctorItem Item(
        string id,
        string status,
        string group = DoctorGroup.Repo,
        Dictionary<string, string>? facts = null,
        DoctorFix? fix = null,
        string[]? waitsFor = null,
        string title = "CLI title",
        string detail = "CLI detail",
        string why = "CLI why") =>
        new(id, group, status, title, detail, why, waitsFor ?? [], facts ?? [], fix);

    public static DoctorItem Machine(string id, string status, Dictionary<string, string>? facts = null, DoctorFix? fix = null) =>
        Item(id, status, DoctorGroup.Machine, facts, fix);

    public static DoctorFix AppFix(string action, string command, string? confirm = null, string? cwd = null) =>
        new(DoctorFixKind.App, action, "CLI label", [command], cwd, confirm);

    public static DoctorFix TerminalFix(string? cwd, params string[] commands) =>
        new(DoctorFixKind.Terminal, null, "CLI label", commands, cwd, null);

    public static DoctorReport Report(params DoctorItem[] items) =>
        new(new Dictionary<string, string> { ["claude"] = "2.1.280" }, items,
            new DoctorSummary(
                items.Count(i => i.Status == DoctorStatus.Ok), items.Count(i => i.Status == DoctorStatus.Need),
                items.Count(i => i.Status == DoctorStatus.Block), items.Count(i => i.Status == DoctorStatus.Wait)));

    public static CheckOutcome Outcome(DoctorReport report) => new(report, CheckProblem.None, @"C:\t\sforge.exe", [], string.Empty);

    /// <summary>A healthy machine: Claude Code, plugin, CLI, git, gh login.</summary>
    public static DoctorItem[] MachineOk() =>
    [
        Machine("claude", DoctorStatus.Ok, new() { ["version"] = "2.1.339", ["minimum"] = "2.1.280" }),
        Machine("plugin", DoctorStatus.Ok, new() { ["id"] = "sforge@sforge", ["version"] = "0.2.0", ["installPath"] = @"C:\p" }),
        Machine("cli", DoctorStatus.Ok, new() { ["version"] = "0.2.0", ["pinned"] = "0.2.0", ["path"] = @"C:\p\tools\sforge.exe" }),
        Machine("git", DoctorStatus.Ok, new() { ["version"] = "2.56.0" }),
    ];

    /// <summary>A repository that is fully set up.</summary>
    public static DoctorItem[] RepoOk(string root) =>
    [
        Item("git-repo", DoctorStatus.Ok, facts: new() { ["root"] = root }),
        Item("sforge-config", DoctorStatus.Ok),
        Item("git-hooks", DoctorStatus.Ok, facts: new() { ["hooksPath"] = "C:/r/.git/sforge-hooks", ["expected"] = "C:/r/.git/sforge-hooks" }),
        Item("repo-cli", DoctorStatus.Ok, facts: new() { ["recorded"] = "C:/p/tools/sforge.exe", ["expected"] = @"C:\p\tools\sforge.exe" }),
    ];

    public static DoctorReport AllOk(string root) => Report([.. MachineOk(), .. RepoOk(root)]);

    /// <summary>A fresh `git init` repository: settings missing (block), hooks and exe not recorded (need), one shared setup fix.</summary>
    public static DoctorReport Fresh(string root, string setupCommand)
    {
        var fix = AppFix("setup", setupCommand);
        return Report(
        [
            .. MachineOk(),
            Item("git-repo", DoctorStatus.Ok, facts: new() { ["root"] = root }),
            Item("sforge-config", DoctorStatus.Block, fix: fix),
            Item("git-hooks", DoctorStatus.Need, facts: new() { ["expected"] = "C:/r/.git/sforge-hooks" }, fix: fix),
            Item("repo-cli", DoctorStatus.Need, facts: new() { ["expected"] = @"C:\p\tools\sforge.exe" }, fix: fix),
        ]);
    }

    /// <summary>After setup with no remote: the settings wait for a local merge (terminal fix), the rest ok.</summary>
    public static DoctorReport AfterSetup(string root) => Report(
    [
        .. MachineOk(),
        Item("git-repo", DoctorStatus.Ok, facts: new() { ["root"] = root }),
        Item("sforge-config", DoctorStatus.Need, facts: new() { ["worktree"] = root + @"\.claude\worktrees\x", ["branch"] = "chore/sforge-setup", ["platform"] = "none" },
            fix: TerminalFix(root, "git switch develop", "git merge --no-ff chore/sforge-setup")),
        Item("git-hooks", DoctorStatus.Ok, facts: new() { ["hooksPath"] = "C:/r/.git/sforge-hooks", ["expected"] = "C:/r/.git/sforge-hooks" }),
        Item("repo-cli", DoctorStatus.Ok, facts: new() { ["recorded"] = "C:/p/tools/sforge.exe", ["expected"] = @"C:\p\tools\sforge.exe" }),
    ]);
}
