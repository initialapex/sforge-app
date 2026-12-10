using System.Diagnostics;

namespace Sforge.App.Core.Clone;

/// <summary>How a clone ended when it did not succeed.</summary>
public enum CloneFailure
{
    None,

    /// <summary>ssh does not know the host yet ("Host key verification failed.").</summary>
    HostKeyUnknown,

    /// <summary>The host's key differs from known_hosts ("REMOTE HOST IDENTIFICATION HAS CHANGED").</summary>
    HostKeyChanged,

    /// <summary>The SSH login was refused ("Permission denied (publickey").</summary>
    AuthFailed,

    Other,
    Canceled,
}

/// <summary>The end of a clone: <see cref="Output"/> is git's stderr; <see cref="Branch"/> the checked-out branch after a success.</summary>
public sealed record CloneResult(CloneFailure Failure, string Output, string? Branch)
{
    public bool Success => Failure == CloneFailure.None;
}

/// <summary>Clones a remote into a folder that does not exist or is empty (clone-command and cancel-cleanup decisions).</summary>
public interface IGitCloner
{
    /// <summary>
    /// Runs the clone. Cancelling ends it with <see cref="CloneFailure.Canceled"/> rather than an exception; a cancelled
    /// or failed clone leaves the destination as it was before (removed, or emptied when it existed empty).
    /// </summary>
    Task<CloneResult> CloneAsync(string url, string destination, IProgress<CloneProgress>? progress, CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs <c>git clone --progress -- &lt;url&gt; &lt;destination&gt;</c> without a console, with the environment of the
/// clone-command decision and the ssh program of <see cref="ISshHostKeys"/>. <paramref name="extraEnvironment"/> is
/// added last (tests pass git config through it).
/// </summary>
public sealed class GitCloner(string git, ISshHostKeys ssh, IReadOnlyDictionary<string, string?>? extraEnvironment = null) : IGitCloner
{
    /// <summary>Raised with the process id of each git clone this cloner starts.</summary>
    public event Action<int>? Started;

    /// <summary>
    /// The start info of the clone: arguments, no window, redirected output, and the environment made from
    /// <paramref name="inherited"/> (the app's own environment) as the clone-command decision says, with
    /// <c>GIT_SSH_COMMAND</c> = <paramref name="gitSshCommand"/> plus <c> -o BatchMode=yes</c>.
    /// </summary>
    public static ProcessStartInfo StartInfo(
        string git,
        string url,
        string destination,
        string gitSshCommand,
        IReadOnlyDictionary<string, string?> inherited,
        IReadOnlyDictionary<string, string?>? extra) => throw new NotImplementedException();

    /// <summary>The failure that git's stderr tells.</summary>
    public static CloneFailure Classify(string stderr) => throw new NotImplementedException();

    public Task<CloneResult> CloneAsync(string url, string destination, IProgress<CloneProgress>? progress, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    // Keeps the analyzers quiet about the stub's unused state until the real body uses it.
    internal string Describe() => $"{git} {ssh} {extraEnvironment?.Count} {Started?.Method.Name}";
}
