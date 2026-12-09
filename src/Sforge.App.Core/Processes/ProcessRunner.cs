namespace Sforge.App.Core.Processes;

/// <summary>Runs a program with <see cref="System.Diagnostics.Process"/>, without a window, reading both outputs.</summary>
public sealed class ProcessRunner : IProcessRunner
{
    public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
