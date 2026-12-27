namespace Sforge.App.Core.Chat;

/// <summary>An event of a transcript and when Claude Code wrote it.</summary>
public sealed record TimedEvent(ChatEvent Event, DateTimeOffset At);

/// <summary>
/// What a read of a transcript found. <see cref="IsFromStart"/> is true for the first read, and when the file was written
/// again: what was read before no longer counts. <see cref="IsCut"/> is true when earlier content was left out.
/// </summary>
public sealed record TranscriptPart(IReadOnlyList<TimedEvent> Events, bool IsFromStart, bool IsCut)
{
    /// <summary>The calls whose subagents have earlier content that was left out.</summary>
    public IReadOnlyList<string> CutAgents { get; init; } = [];
}

/// <summary>The conversations that Claude Code keeps of sessions the app did not start.</summary>
public interface ITranscriptReader
{
    /// <summary>What was added since the last read, with what its subagents wrote; null when Claude Code has no transcript of it.</summary>
    TranscriptPart? ReadNew(string sessionId);
}

/// <summary>
/// Reads <c>&lt;claude config dir&gt;/projects/*/&lt;id&gt;.jsonl</c> and its subagents' own files into the events that the
/// stream of an app session gives (transcript-reader decision). A line it does not know is skipped, one that is still being
/// written is read next time, and of a long file only the last <see cref="MaxFirstRead"/> bytes are read.
/// </summary>
public sealed class ClaudeTranscriptReader : ITranscriptReader
{
    public const int MaxFirstRead = 2 * 1024 * 1024;

    public ClaudeTranscriptReader(IEnvironmentSource environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
    }

    public TranscriptPart? ReadNew(string sessionId) => throw new NotImplementedException();
}
