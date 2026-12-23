namespace Sforge.App.Core.Checks;

/// <summary>
/// The verdicts of every manual case are recorded at <see cref="Head"/> and the lead has not heard of it
/// (undelivered-place decision). It holds only while HEAD is still that commit.
/// </summary>
public sealed record CheckHandoff(string? Head, DateTimeOffset At)
{
    /// <summary>Nothing is left to tell the lead.</summary>
    public static CheckHandoff None { get; } = new(null, default);
}

/// <summary>Keeps the handoff in the worktree's <c>.sforge</c> folder, so it survives a restart (handoff-state decision).</summary>
public interface ICheckHandoffStore
{
    /// <summary><see cref="CheckHandoff.None"/> when there is no file or it cannot be read.</summary>
    CheckHandoff Read(string worktree);

    void Write(string worktree, CheckHandoff handoff);
}

/// <inheritdoc />
public sealed class CheckHandoffStore : ICheckHandoffStore
{
    public const string FileName = "check-handoff.json";

    public CheckHandoff Read(string worktree) => throw new NotImplementedException();

    public void Write(string worktree, CheckHandoff handoff) => throw new NotImplementedException();
}
