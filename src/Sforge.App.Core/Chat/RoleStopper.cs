using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Chat;

/// <summary>claude did not stop a task or a session; <see cref="Reason"/> says why.</summary>
public sealed class StopTaskException : Exception
{
    public StopTaskException(string reason, Exception? inner = null)
        : base(reason, inner)
    {
        Reason = reason;
    }

    public string Reason { get; }
}

/// <summary>Stops a role of the meeting room, which the app did not start.</summary>
public interface IRoleStopper
{
    /// <summary>Throws <see cref="StopTaskException"/> with what claude said when it did not stop the session.</summary>
    Task StopAsync(string sessionId, CancellationToken cancellationToken = default);
}

/// <summary>Runs <c>claude stop &lt;the first 8 characters of the id&gt;</c>.</summary>
public sealed class ClaudeRoleStopper : IRoleStopper
{
    public ClaudeRoleStopper(IProcessRunner runner, string claudeExe)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentException.ThrowIfNullOrEmpty(claudeExe);
    }

    public Task StopAsync(string sessionId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
