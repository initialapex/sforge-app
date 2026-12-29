namespace Sforge.App.Core.Hub;

/// <summary>
/// Stops the claudes that have been idle for the limit, so they give their memory back; the next message resumes the
/// conversation (idle-time decision). Without a limit it does nothing.
/// </summary>
public sealed class IdleStopper : IDisposable
{
    public IdleStopper(AgentSessions sessions, TimeSpan? limit, TimeProvider time) => throw new NotImplementedException();

    public void Dispose()
    {
    }
}
