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
    private const int ShortIdLength = 8;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly IProcessRunner _runner;
    private readonly string _claudeExe;

    public ClaudeRoleStopper(IProcessRunner runner, string claudeExe)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentException.ThrowIfNullOrEmpty(claudeExe);
        _runner = runner;
        _claudeExe = claudeExe;
    }

    public async Task StopAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);
        var id = sessionId[..Math.Min(ShortIdLength, sessionId.Length)];
        var result = await _runner.RunAsync(new ProcessRequest(_claudeExe, ["stop", id], null, Timeout), cancellationToken).ConfigureAwait(true);
        if (!result.Started)
        {
            throw new StopTaskException("claude could not be started");
        }

        if (result.TimedOut)
        {
            throw new StopTaskException($"claude stop did not end within {Timeout.TotalSeconds:0} s");
        }

        if (result.ExitCode != 0)
        {
            var said = new[] { result.StdErr, result.StdOut }.Select(t => t.Trim()).FirstOrDefault(t => t.Length > 0);
            throw new StopTaskException(said ?? $"claude stop ended with code {result.ExitCode}");
        }
    }
}
