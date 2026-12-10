using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Clone;

/// <summary>What <c>ssh -G &lt;host&gt;</c> says about a host: the real host name, the port, and the known_hosts file.</summary>
public sealed record SshEndpoint(string HostName, int Port, string KnownHostsFile);

/// <summary>
/// The ssh of a clone: <see cref="GitCommand"/> goes into <c>GIT_SSH_COMMAND</c> (git's <c>core.sshCommand</c>, else
/// <c>ssh</c>, which Git for Windows resolves to its own ssh); <see cref="Executable"/> is that ssh's program for
/// <c>ssh -G</c>, ssh-keyscan and the <c>ssh -T</c> test (Git for Windows' <c>usr\bin\ssh.exe</c>, else <c>ssh</c>),
/// or null when <c>core.sshCommand</c> names no program file (then no host-key panel is offered).
/// </summary>
public sealed record SshProgram(string GitCommand, string? Executable);

/// <summary>A host key from ssh-keyscan: its type (ED25519, ECDSA, RSA), its SHA256 fingerprint and the scanned line.</summary>
public sealed record HostKey(string Type, string Fingerprint, string KnownHostsLine);

/// <summary>The ssh that git uses, and the host keys it trusts (ssh-program and host-key decisions).</summary>
public interface ISshHostKeys
{
    /// <summary>The ssh that git uses for a clone (ssh-program decision).</summary>
    Task<SshProgram> SshProgramAsync(CancellationToken cancellationToken = default);

    /// <summary>The key the host offers now (ed25519, else ecdsa, else rsa); null when it cannot be scanned.</summary>
    Task<HostKey?> ScanAsync(GitRemoteAddress address, CancellationToken cancellationToken = default);

    /// <summary>Appends the key's scanned line to the known_hosts file that the ssh program reads.</summary>
    Task TrustAsync(GitRemoteAddress address, HostKey key, CancellationToken cancellationToken = default);
}

/// <summary>Runs git, ssh and ssh-keyscan through <see cref="IProcessRunner"/>; <paramref name="fileExists"/> is File.Exists.</summary>
public sealed class SshHostKeys(IProcessRunner runner, Func<string, bool> fileExists, string git = "git") : ISshHostKeys
{
    /// <summary>Reads <c>hostname</c>, <c>port</c> and the first <c>userknownhostsfile</c> of <c>ssh -G</c> output.</summary>
    public static SshEndpoint? ParseSshConfig(string output) => throw new NotImplementedException();

    /// <summary>An MSYS path such as <c>/c/Users/x/.ssh/known_hosts</c> as a Windows path; other paths unchanged.</summary>
    public static string FromMsysPath(string path) => throw new NotImplementedException();

    /// <summary>The preferred key of ssh-keyscan output (<c>#</c> lines ignored): ed25519, else ecdsa, else rsa.</summary>
    public static HostKey? PickKey(string keyscanOutput) => throw new NotImplementedException();

    /// <summary>"SHA256:" and the unpadded base64 of the SHA-256 of the base64-decoded key.</summary>
    public static string Fingerprint(string base64Key) => throw new NotImplementedException();

    /// <summary>Appends one line to a known_hosts file, creating its folder, starting on a new line.</summary>
    public static void AppendKnownHost(string file, string line) => throw new NotImplementedException();

    /// <summary>
    /// The command that tests the SSH login with the same ssh: <c>&amp; "&lt;executable&gt;" -T user@host</c> for a full
    /// path, <c>ssh -T user@host</c> otherwise; <c>-p &lt;port&gt;</c> is added when the address has a port other than 22.
    /// </summary>
    public static string TestCommand(SshProgram program, GitRemoteAddress address) => throw new NotImplementedException();

    public Task<SshProgram> SshProgramAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<HostKey?> ScanAsync(GitRemoteAddress address, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task TrustAsync(GitRemoteAddress address, HostKey key, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    // Keeps the analyzers quiet about the stub's unused state until the real body uses it.
    internal string Describe() => $"{runner} {fileExists} {git}";
}
