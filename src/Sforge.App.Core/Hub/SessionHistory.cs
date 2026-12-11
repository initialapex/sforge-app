namespace Sforge.App.Core.Hub;

/// <summary>
/// Keeps the app's conversations on disk (history-files decision): <c>&lt;data folder&gt;\sessions\&lt;id&gt;\session.json</c> and
/// <c>events.jsonl</c>, one line per conversation input, without the text pieces. After the first successful list of a
/// repository it restores that repository's sessions into the hub; a session whose workspace a successful list of its
/// repository no longer has loses its folder.
/// </summary>
public sealed class SessionHistory : IDisposable
{
    public SessionHistory(ForgeHub hub, string dataRoot, TimeProvider time)
    {
    }

    /// <summary>Completes when everything the hub raised so far is written, restored, or deleted.</summary>
    public Task FlushAsync() => throw new NotImplementedException();

    public void Dispose()
    {
    }
}
