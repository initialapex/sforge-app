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
    public IProgramRun Start(string command, string worktree) => throw new NotImplementedException();
}
