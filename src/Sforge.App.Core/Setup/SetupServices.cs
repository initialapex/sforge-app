// Target stubs: the parameters are read once the members are implemented; remove this line then.
#pragma warning disable CS9113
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
/// or the runner's text for a failure.
/// </summary>
public sealed record CheckOutcome(DoctorReport? Report, CheckProblem Problem, string? ExePath, IReadOnlyList<string> Looked, string Message);

/// <summary>What the start screen says about a recent folder: whether sforge is set up there, and how many workshops.</summary>
public sealed record FolderBadge(bool SetUp, int? Workshops);

/// <summary>The sforge CLI as the screens use it: find the exe for a folder, then run doctor or list.</summary>
public interface ISforgeService
{
    Task<CheckOutcome> CheckAsync(string folder, CancellationToken cancellationToken = default);

    Task<FolderBadge> DescribeAsync(string folder, CancellationToken cancellationToken = default);
}

/// <summary>Runs <see cref="ISforgeService"/> with the exe the locator finds for each folder.</summary>
public sealed class SforgeService(string? sforgeOption, SforgeExeLocator locator, IProcessRunner runner, IFileSystem files) : ISforgeService
{
    public Task<CheckOutcome> CheckAsync(string folder, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<FolderBadge> DescribeAsync(string folder, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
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
    public Task<CommandOutcome> RunAsync(IReadOnlyList<string> commands, string? workingDirectory, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}

/// <summary>Opens a terminal that runs the commands of a terminal fix, for the developer to watch and answer.</summary>
public interface ITerminalLauncher
{
    void Open(IReadOnlyList<string> commands, string? workingDirectory);
}

/// <summary>Windows Terminal when it is installed, otherwise a PowerShell console window.</summary>
public sealed class TerminalLauncher(Func<string, bool> canStart) : ITerminalLauncher
{
    /// <summary>
    /// The wt.exe arguments: a new window, <c>-d &lt;folder&gt;</c> when given, then PowerShell that stays open and
    /// runs the commands joined with <c>\;</c> (wt splits its own command line at a bare <c>;</c>).
    /// </summary>
    public static IReadOnlyList<string> WtArguments(IReadOnlyList<string> commands, string? workingDirectory) =>
        throw new NotImplementedException();

    public void Open(IReadOnlyList<string> commands, string? workingDirectory) =>
        throw new NotImplementedException();
}

/// <summary>File system questions the screens ask; tests replace it.</summary>
public interface IFileSystem
{
    bool DirectoryExists(string path);

    bool FileExists(string path);

    string? ReadAllText(string path);

    void WriteAllText(string path, string text);
}

public sealed class FileSystem : IFileSystem
{
    public bool DirectoryExists(string path) => Directory.Exists(path);

    public bool FileExists(string path) => File.Exists(path);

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

    public string FilePath => Path.Combine(dataRoot, "recent.json");

    public IReadOnlyList<string> Load() => throw new NotImplementedException();

    public void Add(string folder) => throw new NotImplementedException();
}
