using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Sforge.App.Core.Chat;

/// <summary>
/// A long-running program to talk to over its standard streams. <see cref="Environment"/> is the whole environment
/// the program gets (nothing else is inherited).
/// </summary>
public sealed record InteractiveProcessRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    IReadOnlyDictionary<string, string?> Environment);

/// <summary>A started program: UTF-8 (no BOM) streams, read line by line.</summary>
public interface IInteractiveProcess : IDisposable
{
    int Id { get; }

    TextWriter StandardInput { get; }

    TextReader StandardOutput { get; }

    TextReader StandardError { get; }

    /// <summary>Completes with the exit code once the program has exited.</summary>
    Task<int> WaitForExitAsync(CancellationToken cancellationToken = default);

    /// <summary>Stops the program and its child processes.</summary>
    void KillTree();
}

/// <summary>Starts interactive programs (claude); tests replace it.</summary>
public interface IInteractiveProcessStarter
{
    /// <summary>Starts the program; throws <see cref="InvalidOperationException"/> when it cannot be started.</summary>
    IInteractiveProcess Start(InteractiveProcessRequest request);
}

/// <summary>Starts programs with <see cref="System.Diagnostics.Process"/>, without a window and below normal priority.</summary>
public sealed class InteractiveProcessStarter : IInteractiveProcessStarter
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public IInteractiveProcess Start(InteractiveProcessRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var info = new ProcessStartInfo(request.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8NoBom,
            StandardOutputEncoding = Utf8NoBom,
            StandardErrorEncoding = Utf8NoBom,
            WorkingDirectory = request.WorkingDirectory,
        };
        foreach (var argument in request.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        // The request's environment is the whole environment: nothing of this process leaks through.
        info.Environment.Clear();
        foreach (var (name, value) in request.Environment)
        {
            info.Environment[name] = value;
        }

        var process = new Process { StartInfo = info };
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException($"{request.FileName} could not be started.");
            }
        }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException or DirectoryNotFoundException or InvalidOperationException)
        {
            process.Dispose();
            throw e as InvalidOperationException ?? new InvalidOperationException($"{request.FileName} could not be started: {e.Message}", e);
        }

        // Right after the start, before claude starts its tools and builds: the limit holds for what it starts later. A
        // program that stays at normal priority works all the same.
        _ = ProcessPriority.TryLower(process);
        return new StartedProcess(process);
    }

    private sealed class StartedProcess(Process process) : IInteractiveProcess
    {
        public int Id => process.Id;

        public TextWriter StandardInput => process.StandardInput;

        public TextReader StandardOutput => process.StandardOutput;

        public TextReader StandardError => process.StandardError;

        public async Task<int> WaitForExitAsync(CancellationToken cancellationToken = default)
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return process.ExitCode;
        }

        public void KillTree()
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // The process ended on its own before the kill.
            }
            catch (Win32Exception)
            {
                // A child could not be stopped; the rest of the tree is gone.
            }
        }

        public void Dispose() => process.Dispose();
    }
}
