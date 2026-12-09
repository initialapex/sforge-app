// Target stubs: the parameters are read once the members are implemented; remove this line then.
#pragma warning disable CS9113
using System.Text.Json;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Cli;

/// <summary>How a CLI call ended for the app.</summary>
public enum CliStatus
{
    /// <summary>The CLI answered with its JSON envelope; its own exitCode may still be 1 (for example doctor with problems).</summary>
    Ok,

    /// <summary>The exe did not start, did not answer in time, or printed something that is not the JSON envelope.</summary>
    Failed,

    /// <summary>The exe does not know the command: it is older than the app needs.</summary>
    TooOld,
}

/// <summary>The JSON envelope every <c>sforge ... --json</c> prints: <c>{ exitCode, message, data }</c>.</summary>
public sealed record CliResponse(int ExitCode, string Message, JsonElement? Data);

/// <summary>A call's outcome: <see cref="Value"/> is set only when <see cref="Status"/> is <see cref="CliStatus.Ok"/>.</summary>
public sealed record CliResult<T>(CliStatus Status, T? Value, string Message)
    where T : class
{
    public static CliResult<T> Ok(T value, string message) => new(CliStatus.Ok, value, message);

    public static CliResult<T> Failed(string message) => new(CliStatus.Failed, null, message);

    public static CliResult<T> TooOld(string message) => new(CliStatus.TooOld, null, message);
}

/// <summary>
/// The app's client of the sforge CLI (APP-23): it runs one exe with <c>--json</c> and reads only the envelope's
/// exitCode, message and data.
/// </summary>
public sealed class SforgeCli(string exePath, IProcessRunner runner, TimeSpan timeout)
{
    /// <summary>The exit code the CLI uses for a usage error, such as a command it does not know.</summary>
    public const int UsageExitCode = 64;

    public string ExePath { get; } = exePath;

    /// <summary>Runs <c>sforge &lt;arguments&gt; --json</c> in <paramref name="workingDirectory"/>.</summary>
    public Task<CliResult<CliResponse>> RunAsync(string? workingDirectory, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    /// <summary><c>sforge doctor --repo &lt;folder&gt; --json</c>: a report even when items are not ok.</summary>
    public Task<CliResult<DoctorReport>> DoctorAsync(string folder, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    /// <summary><c>sforge list --json</c>, run inside <paramref name="folder"/> (list has no --repo option).</summary>
    public Task<CliResult<IReadOnlyList<WorkshopSummary>>> ListAsync(string folder, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
