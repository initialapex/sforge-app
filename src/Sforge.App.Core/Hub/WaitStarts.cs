namespace Sforge.App.Core.Hub;

/// <summary>
/// Keeps when the app saw each open question and manual case begin to wait, in the data folder (question-start decision).
/// What was there when the app first read a workspace has no start.
/// </summary>
public sealed class WaitStarts : IDisposable
{
    public WaitStarts(ForgeHub hub, string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(dataRoot);
    }

    /// <summary>Completes when everything the hub raised so far is written or restored.</summary>
    public Task FlushAsync() => Task.CompletedTask;

    public void Dispose()
    {
    }
}
