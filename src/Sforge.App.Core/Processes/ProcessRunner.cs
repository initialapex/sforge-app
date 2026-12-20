using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Sforge.App.Core.Processes;

/// <summary>Runs a program with <see cref="System.Diagnostics.Process"/>, without a window, reading both outputs.</summary>
public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var info = new ProcessStartInfo(request.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in request.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        if (request.WorkingDirectory is not null)
        {
            info.WorkingDirectory = request.WorkingDirectory;
        }

        foreach (var name in request.WithoutEnvironment)
        {
            info.Environment.Remove(name);
        }

        foreach (var (name, value) in request.Environment ?? new Dictionary<string, string>())
        {
            info.Environment[name] = value;
        }

        using var process = new Process { StartInfo = info };
        var stdOut = new StringBuilder();
        var stdErr = new StringBuilder();
        process.OutputDataReceived += (_, e) => Append(stdOut, e.Data);
        process.ErrorDataReceived += (_, e) => Append(stdErr, e.Data);
        try
        {
            if (!process.Start())
            {
                return ProcessResult.NotStarted;
            }
        }
        catch (Win32Exception)
        {
            return ProcessResult.NotStarted;
        }
        catch (FileNotFoundException)
        {
            return ProcessResult.NotStarted;
        }
        catch (DirectoryNotFoundException)
        {
            return ProcessResult.NotStarted;
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(request.Timeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new ProcessResult(true, -1, Text(stdOut), Text(stdErr), true);
        }

        return new ProcessResult(true, process.ExitCode, Text(stdOut), Text(stdErr), false);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // The process ended on its own between the timeout and the kill.
        }
        catch (Win32Exception)
        {
            // A child could not be stopped; the rest of the tree is gone.
        }
    }

    private static void Append(StringBuilder buffer, string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (buffer)
        {
            buffer.Append(line).Append('\n');
        }
    }

    private static string Text(StringBuilder buffer)
    {
        lock (buffer)
        {
            return buffer.ToString();
        }
    }
}
