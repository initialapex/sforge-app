namespace Sforge.App.Core.Hub;

/// <summary>
/// Stops the claudes that have been idle for the limit, so they give their memory back; the next message resumes the
/// conversation (idle-time decision). Without a limit it does nothing.
/// </summary>
public sealed class IdleStopper : IDisposable
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(30);

    private readonly ITimer? _timer;

    public IdleStopper(AgentSessions sessions, TimeSpan? limit, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(time);
        if (limit is { } idle)
        {
            // A look does not wait for the one before: a session that is still being stopped holds its turn, so it is passed over.
            _timer = time.CreateTimer(_ => _ = sessions.StopIdleAsync(idle), null, LookEvery, LookEvery);
        }
    }

    public void Dispose() => _timer?.Dispose();
}
