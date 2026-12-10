using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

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
    private static readonly TimeSpan CleanupTime = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan OutputDrainTime = TimeSpan.FromSeconds(3);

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
        IReadOnlyDictionary<string, string?>? extra)
    {
        ArgumentNullException.ThrowIfNull(inherited);
        var info = new ProcessStartInfo(git)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            ArgumentList = { "clone", "--progress", "--", url, destination },
        };

        var environment = info.Environment;
        environment.Clear();
        foreach (var (name, value) in inherited)
        {
            environment[name] = value;
        }

        // A hidden console must never wait for an answer, while Git Credential Manager may still show its own window.
        environment["GIT_TERMINAL_PROMPT"] = "0";
        environment.Remove("GCM_INTERACTIVE");
        if (environment.TryGetValue("GIT_ASKPASS", out var askPass) && string.IsNullOrEmpty(askPass))
        {
            environment.Remove("GIT_ASKPASS");
        }

        environment["GIT_SSH_COMMAND"] = gitSshCommand + " -o BatchMode=yes";
        foreach (var (name, value) in extra ?? new Dictionary<string, string?>())
        {
            environment[name] = value;
        }

        return info;
    }

    /// <summary>The failure that git's stderr tells.</summary>
    public static CloneFailure Classify(string stderr)
    {
        ArgumentNullException.ThrowIfNull(stderr);
        if (stderr.Contains("REMOTE HOST IDENTIFICATION HAS CHANGED", StringComparison.Ordinal))
        {
            return CloneFailure.HostKeyChanged;
        }

        if (stderr.Contains("Host key verification failed.", StringComparison.Ordinal))
        {
            return CloneFailure.HostKeyUnknown;
        }

        return stderr.Contains("Permission denied (publickey", StringComparison.Ordinal) ? CloneFailure.AuthFailed : CloneFailure.Other;
    }

    public async Task<CloneResult> CloneAsync(string url, string destination, IProgress<CloneProgress>? progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        SshProgram program;
        try
        {
            program = await ssh.SshProgramAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new CloneResult(CloneFailure.Canceled, string.Empty, null);
        }

        var existed = Directory.Exists(destination);
        using var process = new Process { StartInfo = StartInfo(git, url, destination, program.GitCommand, CurrentEnvironment(), extraEnvironment) };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            return new CloneResult(CloneFailure.Other, $"{git} could not be started: {ex.Message}", null);
        }

        Started?.Invoke(process.Id);
        var stderr = new StringBuilder();
        var readError = ReadErrorAsync(process.StandardError, stderr, progress);
        var readOutput = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var killed = false;
        await using (cancellationToken.Register(() => killed = Kill(process)).ConfigureAwait(false))
        {
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }

        // A killed tree has closed the pipes; the wait only guards against a grandchild that escaped the kill.
        await Task.WhenAny(Task.WhenAll(readError, readOutput), Task.Delay(OutputDrainTime, CancellationToken.None)).ConfigureAwait(false);
        var output = Text(stderr);
        if (process.ExitCode == 0 && !killed)
        {
            return new CloneResult(CloneFailure.None, output, await BranchAsync(destination).ConfigureAwait(false));
        }

        await CleanUpAsync(destination, existed).ConfigureAwait(false);
        return new CloneResult(killed ? CloneFailure.Canceled : Classify(output), output, null);
    }

    private static Dictionary<string, string?> CurrentEnvironment() =>
        Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
            .ToDictionary(e => (string)e.Key, e => (string?)e.Value, StringComparer.OrdinalIgnoreCase);

    // git writes its progress with '\r' and its messages with '\n': read characters, not lines, and split at both.
    private static async Task ReadErrorAsync(StreamReader reader, StringBuilder all, IProgress<CloneProgress>? progress)
    {
        var buffer = new char[4096];
        var line = new StringBuilder();
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), CancellationToken.None).ConfigureAwait(false)) > 0)
        {
            lock (all)
            {
                all.Append(buffer, 0, count);
            }

            for (var i = 0; i < count; i++)
            {
                if (buffer[i] is '\r' or '\n')
                {
                    Report(line, progress);
                }
                else
                {
                    line.Append(buffer[i]);
                }
            }
        }

        Report(line, progress);
    }

    private static void Report(StringBuilder line, IProgress<CloneProgress>? progress)
    {
        if (line.Length > 0 && progress is not null && CloneProgressParser.Parse(line.ToString()) is { } value)
        {
            progress.Report(value);
        }

        line.Clear();
    }

    private static string Text(StringBuilder buffer)
    {
        lock (buffer)
        {
            return buffer.ToString();
        }
    }

    private static bool Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
            return true;
        }
        catch (InvalidOperationException)
        {
            // git ended on its own just before the cancel.
            return false;
        }
        catch (Win32Exception)
        {
            // A child could not be stopped; git itself is gone.
            return true;
        }
    }

    private async Task<string?> BranchAsync(string destination)
    {
        var info = new ProcessStartInfo(git)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { "-C", destination, "branch", "--show-current" },
        };
        try
        {
            using var process = Process.Start(info)!;
            var branch = (await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false)).Trim();
            await process.WaitForExitAsync().ConfigureAwait(false);
            return process.ExitCode == 0 && branch.Length > 0 ? branch : null;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    // Puts the destination back as it was: removed when the clone made it, emptied when it existed (empty) before.
    // Files can stay locked for a moment after git is killed, and git's pack files are read-only: retry, clearing them.
    private static async Task CleanUpAsync(string destination, bool existed)
    {
        var deadline = DateTime.UtcNow + CleanupTime;
        while (true)
        {
            try
            {
                if (Directory.Exists(destination))
                {
                    RemoveContents(destination, removeSelf: !existed);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (DateTime.UtcNow > deadline)
                {
                    return;
                }

                await Task.Delay(200).ConfigureAwait(false);
            }
        }
    }

    private static void RemoveContents(string folder, bool removeSelf)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        if (removeSelf)
        {
            Directory.Delete(folder, recursive: true);
            return;
        }

        foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo directory)
            {
                directory.Delete(recursive: true);
            }
            else
            {
                entry.Delete();
            }
        }
    }
}
