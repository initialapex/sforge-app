using System.ComponentModel;
using System.Globalization;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Sforge.App.Core.Checks;

/// <summary>What a started run command looks like now.</summary>
/// <param name="HasWindow">A process of the command has a visible window.</param>
/// <param name="HasProcesses">A process that the command started still runs, the command itself included.</param>
/// <param name="ExitCode">How the command itself ended; null while it runs.</param>
/// <param name="Output">What the command and its processes wrote so far.</param>
public sealed record ProgramLook(bool HasWindow, bool HasProcesses, int? ExitCode, string Output);

/// <summary>One run of a run command with every process it started. Disposing it lets go of them; it ends none (app-exit decision).</summary>
public interface IProgramRun : IDisposable
{
    ProgramLook Look();

    /// <summary>Brings the program's window to the front; false when it has none.</summary>
    bool Show();

    /// <summary>Asks every window to close, as its X does; ends nothing by force (close-method decision).</summary>
    void AskToClose();

    /// <summary>Ends the command and every process it started.</summary>
    void Stop();
}

/// <summary>Runs run commands; tests replace it.</summary>
public interface IProgramLauncher
{
    /// <summary>Starts <paramref name="command"/> through cmd.exe in <paramref name="worktree"/>.</summary>
    /// <exception cref="IOException">It cannot be started; the message says why.</exception>
    IProgramRun Start(string command, string worktree);
}

/// <summary>Runs a command in a Windows job object, which holds also what it starts, with the output in a file (track-program decision).</summary>
public sealed class ProgramLauncher : IProgramLauncher
{
    // Below the worktree's .sforge, which git ignores. A file and not a pipe: the program writes on after this app has ended.
    private static readonly string LogFolder = Path.Combine(".sforge", "run");

    public IProgramRun Start(string command, string worktree)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        ArgumentException.ThrowIfNullOrEmpty(worktree);
        if (!Directory.Exists(worktree))
        {
            throw new DirectoryNotFoundException(new Win32Exception(3).Message);
        }

        SafeFileHandle? job = null;
        try
        {
            var log = NewLog(Path.Combine(worktree, LogFolder));
            using var output = File.OpenHandle(log, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Inheritable);
            // A command that reads its input gets its end at once instead of waiting for a console that nobody sees.
            using var input = File.OpenHandle("NUL", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Inheritable);
            job = ProgramNative.CreateJob();
            // With /s cmd takes off the outer quotes only, so the command keeps its own.
            var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            var process = ProgramNative.Start(cmd, $"\"{cmd}\" /d /s /c \"{command}\"", worktree, job, input, output);
            return new ProgramRun(job, process, log);
        }
        catch (Exception ex) when (ex is Win32Exception or UnauthorizedAccessException)
        {
            job?.Dispose();
            throw new IOException(ex.Message, ex);
        }
    }

    // Logs of ended runs go; Windows keeps the one of a program that still writes.
    private static string NewLog(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var old in Directory.EnumerateFiles(folder, "*.log"))
        {
            try
            {
                File.Delete(old);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // In use.
            }
        }

        return Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyyMMdd-HHmmss-fffffff}.log"));
    }
}

internal sealed class ProgramRun(SafeFileHandle job, SafeProcessHandle command, string log) : IProgramRun
{
    /// <summary>How much of the end of the output is kept: a program may write for hours.</summary>
    private const int KeptBytes = 64 * 1024;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // Null when Windows uses UTF-8 for console programs too.
    private static readonly Encoding? Console = CodePagesEncodingProvider.Instance.GetEncoding(ProgramNative.GetOEMCP());

    private long _readLength;
    private string _output = string.Empty;

    public ProgramLook Look()
    {
        // The code before the output: once the command has ended, its last words are there to read.
        var exitCode = ProgramNative.ExitCode(command);
        var processes = ProgramNative.ProcessIds(job);
        return new ProgramLook(ProgramNative.Windows(processes).Count > 0, processes.Count > 0, exitCode, ReadOutput());
    }

    public bool Show()
    {
        if (ProgramNative.Windows(ProgramNative.ProcessIds(job)) is not [var top, ..])
        {
            return false;
        }

        ProgramNative.BringToFront(top);
        return true;
    }

    public void AskToClose() => ProgramNative.Windows(ProgramNative.ProcessIds(job)).ForEach(ProgramNative.AskToClose);

    public void Stop() => ProgramNative.EndAll(job);

    public void Dispose()
    {
        command.Dispose();
        job.Dispose();
    }

    /// <summary>
    /// The text of an output. Each line for itself: dotnet writes UTF-8 and cmd the console's code page into the same file.
    /// </summary>
    private static string Decode(ReadOnlySpan<byte> bytes, Encoding? console)
    {
        var text = new StringBuilder(bytes.Length);
        while (bytes.Length > 0)
        {
            var end = bytes.IndexOf((byte)'\n') is >= 0 and var at ? at + 1 : bytes.Length;
            var line = bytes[..end];
            try
            {
                text.Append(Utf8.GetString(line));
            }
            catch (DecoderFallbackException)
            {
                text.Append((console ?? Encoding.UTF8).GetString(line));
            }

            bytes = bytes[end..];
        }

        // A single return starts the line again, as progress bars do.
        return text.Replace("\r\n", "\n").Replace('\r', '\n').ToString();
    }

    private string ReadOutput()
    {
        try
        {
            using var file = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length == _readLength)
            {
                return _output;
            }

            var length = file.Length;
            var start = Math.Max(0, length - KeptBytes);
            file.Position = start;
            var bytes = new byte[length - start];
            var kept = bytes.AsSpan(0, file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false));
            if (start > 0)
            {
                // The first line is cut, perhaps within a character.
                kept = kept[(kept.IndexOf((byte)'\n') + 1)..];
            }

            (_output, _readLength) = (Decode(kept, Console), length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // What was read before stays.
        }

        return _output;
    }
}
