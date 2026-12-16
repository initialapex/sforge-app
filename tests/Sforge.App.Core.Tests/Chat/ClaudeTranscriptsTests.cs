using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>Whether Claude Code still has a chat's transcript: a chat without one is read-only (readonly, chat-design).</summary>
public sealed class ClaudeTranscriptsTests : IDisposable
{
    private const string Id = "e04d0000-1111-2222-3333-444455556666";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static ClaudeTranscripts With(params (string Name, string Value)[] variables) =>
        new(new FakeEnvironmentSource(variables.ToDictionary(v => v.Name, v => (string?)v.Value, StringComparer.OrdinalIgnoreCase), null));

    private void Transcript(string configDir, string project, string id)
    {
        var folder = Path.Combine(configDir, "projects", project);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, id + ".jsonl"), "{}\n");
    }

    [Fact]
    [Trait("AC", "chats.failed-readonly")]
    public void Exists_FindsTheTranscript_InAnyProjectOfClaudeConfigDir()
    {
        var config = Path.Combine(_root, "claude-config");
        Transcript(config, "C--work-repo--claude-worktrees-probe", Id);
        var transcripts = With(("CLAUDE_CONFIG_DIR", config), ("USERPROFILE", Path.Combine(_root, "home")));

        Assert.True(transcripts.Exists(Id));
        Assert.False(transcripts.Exists("91aa0000-1111-2222-3333-444455556666"));
    }

    [Fact]
    [Trait("AC", "chats.failed-readonly")]
    public void Exists_WithoutClaudeConfigDir_LooksInTheUserProfilesDotClaude()
    {
        var home = Path.Combine(_root, "home");
        Transcript(Path.Combine(home, ".claude"), "C--work-repo", Id);
        var transcripts = With(("USERPROFILE", home));

        Assert.True(transcripts.Exists(Id));
    }

    [Fact]
    [Trait("AC", "chats.failed-readonly")]
    public void Exists_IsFalse_WhenClaudeCodeRemovedTheTranscript()
    {
        var config = Path.Combine(_root, "claude-config");
        Directory.CreateDirectory(Path.Combine(config, "projects", "C--work-repo"));
        var transcripts = With(("CLAUDE_CONFIG_DIR", config));

        Assert.False(transcripts.Exists(Id));
    }

    [Fact]
    [Trait("AC", "chats.failed-readonly")]
    public void Exists_IsFalse_WhenClaudeCodeHasNoProjectsFolder()
    {
        var transcripts = With(("CLAUDE_CONFIG_DIR", Path.Combine(_root, "nothing-here")));

        Assert.False(transcripts.Exists(Id));
    }
}
