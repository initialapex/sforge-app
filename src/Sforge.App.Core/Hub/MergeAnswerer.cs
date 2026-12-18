using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Hub;

/// <summary>
/// Answers a PR or MR card for the developer (auto-answer-on-merge): once the merge check lists the workspace merged
/// while its app session waits on the card, it answers option 1 once, marked <see cref="PermissionAnswer.ByApp"/>.
/// <paramref name="post"/> runs the answer after the hub change that triggered it, never inside it.
/// </summary>
public sealed class MergeAnswerer : IDisposable
{
    public MergeAnswerer(ForgeHub hub, IAgentSessions sessions, Action<Action>? post = null)
    {
        throw new NotImplementedException();
    }

    public void Dispose()
    {
    }
}
