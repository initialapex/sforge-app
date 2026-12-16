using Sforge.App.Core.Chat;

namespace Sforge.App.Tests.Fakes;

/// <summary>Claude Code's transcripts: every id has one except those in <see cref="Missing"/>.</summary>
public sealed class FakeClaudeTranscripts : IClaudeTranscripts
{
    public HashSet<string> Missing { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool Exists(string id) => !Missing.Contains(id);
}
