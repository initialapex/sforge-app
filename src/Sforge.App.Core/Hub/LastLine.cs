namespace Sforge.App.Core.Hub;

/// <summary>The last finished sentence that a workspace's agent wrote, and when (last-line-text decision).</summary>
public sealed record LastLine(string Text, DateTimeOffset At)
{
    /// <summary>
    /// The last finished line of the lead's text that is neither blank nor code, without its markdown marks; a line still
    /// being written counts up to its last sentence mark. Null when there is none.
    /// </summary>
    public static LastLine? Of(Transcript transcript) => throw new NotImplementedException();
}
