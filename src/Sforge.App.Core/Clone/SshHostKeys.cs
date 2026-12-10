using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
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
public sealed partial class SshHostKeys(IProcessRunner runner, Func<string, bool> fileExists, string git = "git") : ISshHostKeys
{
    private const string DefaultSsh = "ssh";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    // Key types by preference: the first one the host offers is shown and trusted.
    private static readonly (string Prefix, string Type)[] KeyTypes = [("ssh-ed25519", "ED25519"), ("ecdsa-sha2-", "ECDSA"), ("ssh-rsa", "RSA")];

    /// <summary>Reads <c>hostname</c>, <c>port</c> and the first <c>userknownhostsfile</c> of <c>ssh -G</c> output.</summary>
    public static SshEndpoint? ParseSshConfig(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        string? host = null, knownHosts = null;
        var port = 22;
        foreach (var line in output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var space = line.IndexOf(' ', StringComparison.Ordinal);
            if (space <= 0)
            {
                continue;
            }

            var value = line[(space + 1)..].Trim();
            switch (line[..space].ToLowerInvariant())
            {
                case "hostname":
                    host = value;
                    break;
                case "port" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number):
                    port = number;
                    break;
                case "userknownhostsfile":
                    knownHosts = FirstPath(value);
                    break;
            }
        }

        return host is { Length: > 0 } && knownHosts is { Length: > 0 } ? new SshEndpoint(host, port, FromMsysPath(knownHosts)) : null;
    }

    /// <summary>An MSYS path such as <c>/c/Users/x/.ssh/known_hosts</c> as a Windows path; other paths unchanged.</summary>
    public static string FromMsysPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return MsysDrive().Match(path) is { Success: true } match
            ? char.ToUpperInvariant(match.Groups["drive"].Value[0]) + ":" + (match.Groups["rest"].Value is { Length: > 0 } rest ? rest.Replace('/', '\\') : "\\")
            : path;
    }

    /// <summary>The preferred key of ssh-keyscan output (<c>#</c> lines ignored): ed25519, else ecdsa, else rsa.</summary>
    public static HostKey? PickKey(string keyscanOutput)
    {
        ArgumentNullException.ThrowIfNull(keyscanOutput);
        var keys = new List<(int Rank, HostKey Key)>();
        foreach (var line in keyscanOutput.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (line.StartsWith('#') || parts.Length < 3)
            {
                continue;
            }

            var rank = Array.FindIndex(KeyTypes, t => parts[1].StartsWith(t.Prefix, StringComparison.Ordinal));
            if (rank < 0 || TryFingerprint(parts[2]) is not { } fingerprint)
            {
                continue;
            }

            keys.Add((rank, new HostKey(KeyTypes[rank].Type, fingerprint, line)));
        }

        return keys.Count == 0 ? null : keys.MinBy(k => k.Rank).Key;
    }

    /// <summary>"SHA256:" and the unpadded base64 of the SHA-256 of the base64-decoded key.</summary>
    public static string Fingerprint(string base64Key) =>
        "SHA256:" + Convert.ToBase64String(SHA256.HashData(Convert.FromBase64String(base64Key))).TrimEnd('=');

    /// <summary>Appends one line to a known_hosts file, creating its folder, starting on a new line.</summary>
    public static void AppendKnownHost(string file, string line)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (Path.GetDirectoryName(file) is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
        }

        var existing = File.Exists(file) ? File.ReadAllText(file) : string.Empty;
        var separator = existing.Length > 0 && !existing.EndsWith('\n') ? "\n" : string.Empty;
        File.AppendAllText(file, separator + line + "\n");
    }

    /// <summary>
    /// The command that tests the SSH login with the same ssh: <c>&amp; "&lt;executable&gt;" -T user@host</c> for a full
    /// path, <c>ssh -T user@host</c> otherwise; <c>-p &lt;port&gt;</c> is added when the address has a port other than 22.
    /// </summary>
    public static string TestCommand(SshProgram program, GitRemoteAddress address)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(address);
        var executable = program.Executable ?? DefaultSsh;
        var ssh = Path.IsPathRooted(executable) ? $"& \"{executable}\"" : executable;
        var port = address.Port is { } p && p != 22 ? " -p " + p.ToString(CultureInfo.InvariantCulture) : string.Empty;
        return $"{ssh} -T {address.User ?? "git"}@{address.Host}{port}";
    }

    public async Task<SshProgram> SshProgramAsync(CancellationToken cancellationToken = default)
    {
        var config = await runner.RunAsync(new ProcessRequest(git, ["config", "--get", "core.sshCommand"], null, Timeout), cancellationToken).ConfigureAwait(false);
        var command = config is { Started: true, ExitCode: 0 } ? config.StdOut.Trim() : string.Empty;
        if (command.Length > 0 && !IsPlainSsh(ProgramOf(command)))
        {
            var program = ProgramOf(command);
            var path = Path.IsPathRooted(program) ? program.Replace('/', '\\') : null;
            return new SshProgram(command, path is not null && fileExists(path) ? path : null);
        }

        // Git for Windows runs "ssh" from its own usr\bin, not the one on PATH: <git root> is the exec path up three folders.
        var execPath = await runner.RunAsync(new ProcessRequest(git, ["--exec-path"], null, Timeout), cancellationToken).ConfigureAwait(false);
        var root = execPath is { Started: true, ExitCode: 0 } ? Up(execPath.StdOut.Trim(), 3) : null;
        var gitSsh = root is null ? null : Path.Combine(root, "usr", "bin", "ssh.exe");
        return new SshProgram(command.Length > 0 ? command : DefaultSsh, gitSsh is not null && fileExists(gitSsh) ? gitSsh : DefaultSsh);
    }

    public async Task<HostKey?> ScanAsync(GitRemoteAddress address, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        var program = await SshProgramAsync(cancellationToken).ConfigureAwait(false);
        if (program.Executable is not { } ssh)
        {
            return null;
        }

        var endpoint = await EndpointAsync(ssh, address, cancellationToken).ConfigureAwait(false);
        var keyscan = Path.IsPathRooted(ssh) ? Path.Combine(Path.GetDirectoryName(ssh)!, "ssh-keyscan.exe") : "ssh-keyscan";
        if (Path.IsPathRooted(keyscan) && !fileExists(keyscan))
        {
            return null;
        }

        var host = endpoint?.HostName ?? address.Host;
        var port = endpoint?.Port ?? address.Port ?? 22;
        var scan = await runner.RunAsync(
            new ProcessRequest(keyscan, ["-p", port.ToString(CultureInfo.InvariantCulture), host], null, Timeout), cancellationToken).ConfigureAwait(false);
        return scan.Started ? PickKey(scan.StdOut) : null;
    }

    public async Task TrustAsync(GitRemoteAddress address, HostKey key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(key);
        var program = await SshProgramAsync(cancellationToken).ConfigureAwait(false);
        var endpoint = program.Executable is { } ssh ? await EndpointAsync(ssh, address, cancellationToken).ConfigureAwait(false) : null;
        if (endpoint is null)
        {
            throw new InvalidOperationException($"ssh -G {address.Host} did not name the known_hosts file.");
        }

        AppendKnownHost(endpoint.KnownHostsFile, key.KnownHostsLine);
    }

    private async Task<SshEndpoint?> EndpointAsync(string ssh, GitRemoteAddress address, CancellationToken cancellationToken)
    {
        List<string> arguments = ["-G"];
        if (address.Port is { } port)
        {
            arguments.AddRange(["-p", port.ToString(CultureInfo.InvariantCulture)]);
        }

        arguments.Add(address.Host);
        var result = await runner.RunAsync(new ProcessRequest(ssh, arguments, null, Timeout), cancellationToken).ConfigureAwait(false);
        return result is { Started: true, ExitCode: 0 } ? ParseSshConfig(result.StdOut) : null;
    }

    // The program of a command line: the quoted first part, or the text up to the first space.
    private static string ProgramOf(string command)
    {
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            return end > 0 ? command[1..end] : command[1..];
        }

        var space = command.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 ? command[..space] : command;
    }

    private static bool IsPlainSsh(string program) =>
        string.Equals(program, DefaultSsh, StringComparison.OrdinalIgnoreCase) || string.Equals(program, "ssh.exe", StringComparison.OrdinalIgnoreCase);

    // ssh -G prints the files separated by spaces; a space inside a path is followed by more of the path, not by a new
    // path start ("/", "~" or a drive letter).
    private static string FirstPath(string value) => NextPathStart().Match(value) is { Success: true } next ? value[..next.Index] : value;

    private static string? Up(string path, int levels)
    {
        string? folder = path;
        for (var i = 0; i < levels && folder is not null; i++)
        {
            folder = Path.GetDirectoryName(folder);
        }

        return folder is { Length: > 0 } && folder.Trim('\\', '/').Length > 0 ? folder : null;
    }

    private static string? TryFingerprint(string base64Key)
    {
        try
        {
            return Fingerprint(base64Key);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^/(?<drive>[a-zA-Z])(?<rest>/.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex MsysDrive();

    [GeneratedRegex(@" (?=/|~|[A-Za-z]:)", RegexOptions.CultureInvariant)]
    private static partial Regex NextPathStart();
}
