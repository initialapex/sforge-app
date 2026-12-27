using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Hub;

/// <summary>
/// Tells the hub what is new in the transcripts of the sessions that the app did not start (transcript-reader decision):
/// the one being viewed every <see cref="ViewedInterval"/>, the others every <see cref="OtherInterval"/>, and all of them
/// after a new list.
/// </summary>
public sealed class TranscriptSource : IDisposable
{
    public static readonly TimeSpan ViewedInterval = TimeSpan.FromSeconds(0.5);

    public static readonly TimeSpan OtherInterval = TimeSpan.FromSeconds(5);

    public TranscriptSource(ForgeHub hub, ITranscriptReader reader, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(time);
    }

    /// <summary>The listed session whose conversation shows; null when none does.</summary>
    public void View(string? sessionId) => throw new NotImplementedException();

    public void Dispose()
    {
    }
}
