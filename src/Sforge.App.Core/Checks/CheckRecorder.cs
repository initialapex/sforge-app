using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Checks;

/// <summary>What the developer judged on the card of a manual case.</summary>
public enum CheckVerdict
{
    Pass,
    Fail,
}

/// <summary>How writing a verdict ended.</summary>
public enum CheckRecordStatus
{
    Recorded,

    /// <summary>HEAD is not the commit the developer inspected: nothing was written (bound-commit decision).</summary>
    HeadMoved,

    /// <summary>The exe does not know <c>--commit</c> and would record the result at HEAD: nothing was run (refuse-old-cli decision).</summary>
    CliTooOld,

    /// <summary>Nothing was written; <see cref="CheckRecordResult.Message"/> says why.</summary>
    Failed,
}

/// <summary><see cref="Head"/> is the full sha of the new HEAD when the status is <see cref="CheckRecordStatus.HeadMoved"/>.</summary>
public sealed record CheckRecordResult(CheckRecordStatus Status, string? Head = null, string? Message = null);

/// <summary>Records the developer's verdicts on manual cases with <c>sforge verify record</c>.</summary>
public interface ICheckRecorder
{
    /// <summary>The app opened the repository; its records run the exe its environment check used.</summary>
    void Use(string repository, string exePath);

    /// <summary>True when the exe of <paramref name="repository"/> (null: the one opened last) lists <c>--commit</c> in its help (cli-contract decision).</summary>
    Task<bool> IsSupportedAsync(string? repository, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the verdict in <paramref name="worktree"/> for <paramref name="commit"/>, the full sha the developer
    /// inspected. Never throws for a failure of the CLI.
    /// </summary>
    Task<CheckRecordResult> RecordAsync(
        string? repository, string worktree, string caseId, CheckVerdict verdict, string commit, string? note, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class CheckRecorder(IProcessRunner runner) : ICheckRecorder
{
    /// <summary>Runs the exe; the members use it once they are implemented.</summary>
    internal IProcessRunner Runner { get; } = runner;

    public void Use(string repository, string exePath) => throw new NotImplementedException();

    public Task<bool> IsSupportedAsync(string? repository, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<CheckRecordResult> RecordAsync(
        string? repository, string worktree, string caseId, CheckVerdict verdict, string commit, string? note, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
