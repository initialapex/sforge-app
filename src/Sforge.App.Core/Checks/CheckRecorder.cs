using System.Text.Json;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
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

    /// <summary>What the exe of <paramref name="repository"/> (null: the one opened last) says its version is; null when it cannot be read.</summary>
    Task<string?> VersionAsync(string? repository, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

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
    // The exit code of a record that the CLI refused because of its data.reason.
    private const int RefusedExitCode = 4;

    // Recording takes well under a second; the limit only stops a hung exe.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly RepositoryExes _exes = new();

    public void Use(string repository, string exePath) => _exes.Use(repository, exePath);

    public async Task<bool> IsSupportedAsync(string? repository, CancellationToken cancellationToken = default) =>
        _exes.OfOrLast(repository) is { } use
        && KnowsCommit(await HelpAsync(use.ExePath, cancellationToken).ConfigureAwait(false));

    public async Task<string?> VersionAsync(string? repository, CancellationToken cancellationToken = default) =>
        _exes.OfOrLast(repository) is { } use
            ? await new SforgeCli(use.ExePath, runner, Timeout).VersionAsync(cancellationToken).ConfigureAwait(false)
            : null;

    public async Task<CheckRecordResult> RecordAsync(
        string? repository, string worktree, string caseId, CheckVerdict verdict, string commit, string? note, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(worktree);
        ArgumentException.ThrowIfNullOrEmpty(caseId);
        ArgumentException.ThrowIfNullOrEmpty(commit);
        if (_exes.OfOrLast(repository) is not { } use)
        {
            return Failed("No sforge.exe is known for this repository.");
        }

        // Asked before every record: another version may have replaced the exe since the last one.
        var help = await HelpAsync(use.ExePath, cancellationToken).ConfigureAwait(false);
        if (!help.Started || help.TimedOut)
        {
            return Failed(help.Started ? $"{use.ExePath} timed out after {Timeout.TotalSeconds:0} s." : $"{use.ExePath} could not be started.");
        }

        if (!KnowsCommit(help))
        {
            return new CheckRecordResult(CheckRecordStatus.CliTooOld);
        }

        List<string> arguments = ["verify", "record", caseId, verdict == CheckVerdict.Pass ? "PASS" : "FAIL", "--by", "developer", "--commit", commit];
        if (!string.IsNullOrWhiteSpace(note))
        {
            arguments.AddRange(["--note", note]);
        }

        var run = await new SforgeCli(use.ExePath, runner, Timeout).RunAsync(worktree, arguments, cancellationToken).ConfigureAwait(false);
        if (run.Value is not { } response)
        {
            return Failed(run.Message);
        }

        if (response.ExitCode == 0)
        {
            return new CheckRecordResult(CheckRecordStatus.Recorded);
        }

        return response.ExitCode == RefusedExitCode && Text(response.Data, "reason") == "head-moved" && Text(response.Data, "head") is { Length: > 0 } head
            ? new CheckRecordResult(CheckRecordStatus.HeadMoved, head, response.Message)
            : Failed(string.IsNullOrWhiteSpace(response.Message) ? $"sforge verify record exited with code {response.ExitCode}." : response.Message);
    }

    // The help is plain text, not the JSON envelope.
    private Task<ProcessResult> HelpAsync(string exePath, CancellationToken cancellationToken) =>
        runner.RunAsync(new ProcessRequest(exePath, ["verify", "--help"], null, Timeout), cancellationToken);

    private static bool KnowsCommit(ProcessResult help) => help.StdOut.Contains("--commit <sha>", StringComparison.Ordinal);

    private static CheckRecordResult Failed(string message) => new(CheckRecordStatus.Failed, Message: message);

    private static string? Text(JsonElement? data, string name) =>
        data is { ValueKind: JsonValueKind.Object } values && values.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
