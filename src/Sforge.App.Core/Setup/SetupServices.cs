using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Setup;

/// <summary>What stopped the check before a report existed.</summary>
public enum CheckProblem
{
    None,
    CliNotFound,
    CliTooOld,
    CliFailed,
}

/// <summary>
/// The result of checking a folder: the doctor report, or the problem with the CLI itself. <see cref="ExePath"/> is the
/// exe that ran (or was too old); <see cref="Looked"/> the places the locator tried; <see cref="Message"/> the CLI's
/// or the runner's text for a failure. <see cref="ExeVersion"/> is the first line of <c>&lt;exe&gt; --version</c> after a
/// report, null when it could not be read.
/// </summary>
public sealed record CheckOutcome(
    DoctorReport? Report, CheckProblem Problem, string? ExePath, IReadOnlyList<string> Looked, string Message, string? ExeVersion = null);

/// <summary>What the start screen says about a recent folder: whether sforge is set up there, and how many workshops.</summary>
public sealed record FolderBadge(bool SetUp, int? Workshops);

/// <summary>The sforge CLI as the screens use it: find the exe for a folder, then run doctor or list.</summary>
public interface ISforgeService
{
    Task<CheckOutcome> CheckAsync(string folder, CancellationToken cancellationToken = default);

    /// <summary>The exe that was found last for the folder, by a check or by a list; null when none was.</summary>
    string? KnownExe(string folder) => null;

    Task<FolderBadge> DescribeAsync(string folder, CancellationToken cancellationToken = default);
}

/// <summary>Runs <see cref="ISforgeService"/> with the exe the locator finds for each folder.</summary>
public sealed class SforgeService(string? sforgeOption, SforgeExeLocator locator, IProcessRunner runner, IFileSystem files) : ISforgeService
{
    private static readonly TimeSpan DoctorTimeout = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan ListTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(10);

    public async Task<CheckOutcome> CheckAsync(string folder, CancellationToken cancellationToken = default)
    {
        var location = await locator.LocateAsync(sforgeOption, folder, cancellationToken).ConfigureAwait(false);
        if (location.Path is null)
        {
            return new CheckOutcome(null, CheckProblem.CliNotFound, null, location.Looked, string.Empty);
        }

        var result = await new SforgeCli(location.Path, runner, DoctorTimeout).DoctorAsync(folder, cancellationToken).ConfigureAwait(false);
        var problem = result.Status switch
        {
            CliStatus.Ok => CheckProblem.None,
            CliStatus.TooOld => CheckProblem.CliTooOld,
            _ => CheckProblem.CliFailed,
        };
        // The version of the exe the app runs, which may differ from the plugin's CLI that doctor checks.
        var version = result.Value is null ? null
            : await new SforgeCli(location.Path, runner, VersionTimeout).VersionAsync(cancellationToken).ConfigureAwait(false);
        return new CheckOutcome(result.Value, problem, location.Path, location.Looked, result.Message, version);
    }

    public string? KnownExe(string folder) => locator.Known(folder);

    public async Task<FolderBadge> DescribeAsync(string folder, CancellationToken cancellationToken = default)
    {
        if (!files.FileExists(Path.Combine(folder, ".sforge.json")))
        {
            return new FolderBadge(false, null);
        }

        var location = await locator.LocateAsync(sforgeOption, folder, cancellationToken).ConfigureAwait(false);
        if (location.Path is null)
        {
            return new FolderBadge(true, null);
        }

        var list = await new SforgeCli(location.Path, runner, ListTimeout).ListAsync(folder, cancellationToken).ConfigureAwait(false);
        return new FolderBadge(true, list.Status == CliStatus.Ok ? list.Value!.Count : null);
    }
}

/// <summary>The output of running a fix's commands: success only when every command exited 0.</summary>
public sealed record CommandOutcome(bool Success, string Output);

/// <summary>Runs the PowerShell commands of an app fix one after another, stopping at the first failure.</summary>
public interface ICommandRunner
{
    Task<CommandOutcome> RunAsync(IReadOnlyList<string> commands, string? workingDirectory, CancellationToken cancellationToken = default);
}

/// <summary>Runs each command as <c>powershell -NoProfile -Command "&lt;command&gt;; exit $LASTEXITCODE"</c>.</summary>
public sealed class PowerShellCommandRunner(IProcessRunner runner, TimeSpan timeout) : ICommandRunner
{
    public async Task<CommandOutcome> RunAsync(IReadOnlyList<string> commands, string? workingDirectory, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var output = new StringBuilder();
        foreach (var command in commands)
        {
            var result = await runner.RunAsync(
                new ProcessRequest("powershell.exe", ["-NoProfile", "-Command", command + "; exit $LASTEXITCODE"], workingDirectory, timeout),
                cancellationToken).ConfigureAwait(false);
            if (!result.Started)
            {
                output.Append("powershell.exe could not be started.\n");
                return new CommandOutcome(false, output.ToString());
            }

            output.Append(result.StdOut);
            output.Append(result.StdErr);
            if (result.TimedOut)
            {
                output.Append(FormattableString.Invariant($"Stopped after {timeout.TotalMinutes:0} min: {command}\n"));
                return new CommandOutcome(false, output.ToString());
            }

            if (result.ExitCode != 0)
            {
                output.Append(FormattableString.Invariant($"Exit code {result.ExitCode}: {command}\n"));
                return new CommandOutcome(false, output.ToString());
            }
        }

        return new CommandOutcome(true, output.ToString());
    }
}

/// <summary>Opens a terminal that runs the commands of a terminal fix, for the developer to watch and answer.</summary>
public interface ITerminalLauncher
{
    void Open(IReadOnlyList<string> commands, string? workingDirectory);
}

/// <summary>Windows Terminal when it is installed, otherwise a PowerShell console window.</summary>
public sealed class TerminalLauncher(Func<string, bool> canStart) : ITerminalLauncher
{
    private const string WindowsTerminal = "wt.exe";

    /// <summary>
    /// The wt.exe arguments: a new window, <c>-d &lt;folder&gt;</c> when given, then PowerShell that stays open and
    /// runs the commands joined with <c>\;</c> (wt splits its own command line at a bare <c>;</c>). No commands: a
    /// plain PowerShell in the folder.
    /// </summary>
    public static IReadOnlyList<string> WtArguments(IReadOnlyList<string> commands, string? workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var arguments = new List<string> { "-w", "new" };
        if (!string.IsNullOrEmpty(workingDirectory))
        {
            arguments.Add("-d");
            arguments.Add(workingDirectory);
        }

        arguments.Add("powershell");
        arguments.AddRange(PowerShellArguments(commands.Select(c => c.Replace(";", @"\;", StringComparison.Ordinal)).ToList(), @"\; "));
        return arguments;
    }

    // PowerShell that stays open and runs the commands; without commands -Command is left out, because
    // "-Command" with an empty argument makes PowerShell print a usage error.
    private static List<string> PowerShellArguments(IReadOnlyList<string> commands, string separator) =>
        commands.Count == 0 ? ["-NoExit"] : ["-NoExit", "-Command", string.Join(separator, commands)];

    public void Open(IReadOnlyList<string> commands, string? workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ProcessStartInfo info;
        if (canStart(WindowsTerminal))
        {
            info = new ProcessStartInfo(WindowsTerminal);
            foreach (var argument in WtArguments(commands, workingDirectory))
            {
                info.ArgumentList.Add(argument);
            }
        }
        else
        {
            // A console program started from a windowed app gets a console window of its own.
            info = new ProcessStartInfo("powershell.exe");
            foreach (var argument in PowerShellArguments(commands, "; "))
            {
                info.ArgumentList.Add(argument);
            }

            if (!string.IsNullOrEmpty(workingDirectory))
            {
                info.WorkingDirectory = workingDirectory;
            }
        }

        info.UseShellExecute = false;
        using var process = Process.Start(info);
    }
}

/// <summary>File system questions the screens ask; tests replace it.</summary>
public interface IFileSystem
{
    bool DirectoryExists(string path);

    bool FileExists(string path);

    /// <summary>True when the folder exists and holds at least one file or folder.</summary>
    bool DirectoryHasEntries(string path);

    string? ReadAllText(string path);

    void WriteAllText(string path, string text);
}

public sealed class FileSystem : IFileSystem
{
    public bool DirectoryExists(string path) => Directory.Exists(path);

    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryHasEntries(string path) => Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any();

    public string? ReadAllText(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

    public void WriteAllText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}

/// <summary>
/// The recently opened folders, newest first, each once (paths compared without case), at most
/// <see cref="Limit"/>, kept in <c>&lt;data-dir&gt;\recent.json</c>. Folders that no longer exist are left out of
/// <see cref="Load"/>.
/// </summary>
public sealed class RecentFolders(string dataRoot, IFileSystem files)
{
    public const int Limit = 10;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string FilePath => Path.Combine(dataRoot, "recent.json");

    public IReadOnlyList<string> Load() => [.. Stored().Where(files.DirectoryExists)];

    public void Add(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        var list = Stored().Where(f => !string.Equals(f, folder, StringComparison.OrdinalIgnoreCase)).Prepend(folder).Take(Limit).ToList();
        files.WriteAllText(FilePath, JsonSerializer.Serialize(list, Json));
    }

    // Every stored folder, existing or not; a missing or broken file reads as empty.
    private List<string> Stored()
    {
        var text = files.ReadAllText(FilePath);
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string?>>(text)?.OfType<string>().Where(f => f.Length > 0).ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
