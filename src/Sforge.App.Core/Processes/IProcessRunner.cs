namespace Sforge.App.Core.Processes;

/// <summary>
/// One run of an outside program: no window, output captured, stopped after <see cref="Timeout"/>.
/// <see cref="Environment"/> holds variables set for this run on top of the app's own; null sets none.
/// </summary>
public sealed record ProcessRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    string? WorkingDirectory,
    TimeSpan Timeout,
    IReadOnlyDictionary<string, string>? Environment = null)
{
    /// <summary>Variables of the app's own environment that this run does not get.</summary>
    public IReadOnlyList<string> WithoutEnvironment { get; init; } = [];
}

/// <summary>
/// What a run produced. <see cref="Started"/> is false when the program could not be started (not found);
/// <see cref="TimedOut"/> is true when it was stopped at the timeout, together with its child processes.
/// </summary>
public sealed record ProcessResult(bool Started, int ExitCode, string StdOut, string StdErr, bool TimedOut)
{
    public static ProcessResult NotStarted { get; } = new(false, -1, string.Empty, string.Empty, false);
}

/// <summary>Runs outside programs (sforge, claude, git, powershell); tests replace it.</summary>
public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default);
}
