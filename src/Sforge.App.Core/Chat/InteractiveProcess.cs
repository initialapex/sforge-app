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

/// <summary>Starts programs with <see cref="System.Diagnostics.Process"/>, without a window.</summary>
public sealed class InteractiveProcessStarter : IInteractiveProcessStarter
{
    public IInteractiveProcess Start(InteractiveProcessRequest request) => throw new NotImplementedException();
}
