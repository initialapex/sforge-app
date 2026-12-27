using System.Text;
using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>
/// The transcripts of sessions the app did not start (transcript-reader). The lines have the shape that Claude Code 2.1.348
/// writes; what the reader does not know must never stop it, because the format is not documented.
/// </summary>
public sealed class TranscriptReaderTests : IDisposable
{
    private const string Session = "7e5a0000-1111-2222-3333-444455556666";
    private const string At = "2026-12-28T01:00:00.000Z";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly ClaudeTranscriptReader _reader;

    public TranscriptReaderTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Main)!);
        _reader = new ClaudeTranscriptReader(new FakeEnvironmentSource(
            new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["CLAUDE_CONFIG_DIR"] = Path.Combine(_root, "config"), ["USERPROFILE"] = Path.Combine(_root, "home") }, null));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Main => Path.Combine(_root, "config", "projects", "C--work-repo--claude-worktrees-w1", Session + ".jsonl");

    private static string Line(object value) => JsonSerializer.Serialize(value) + "\n";

    private static string User(string text, string at = At, bool isMeta = false) => isMeta
        ? Line(new { type = "user", isMeta = true, timestamp = at, message = new { role = "user", content = text } })
        : Line(new { type = "user", timestamp = at, message = new { role = "user", content = text } });

    private static string Text(string text, string at = At) =>
        Line(new { type = "assistant", timestamp = at, message = new { role = "assistant", content = new[] { new { type = "text", text } } } });

    private static string Tool(string id, string name, object input) =>
        Line(new { type = "assistant", timestamp = At, message = new { role = "assistant", content = new[] { new { type = "tool_use", id, name, input } } } });

    private static string Result(string id, string content, bool isError = false) =>
        Line(new { type = "user", timestamp = At, message = new { role = "user", content = new[] { new { type = "tool_result", tool_use_id = id, content, is_error = isError } } } });

    private void Append(params string[] lines) => File.AppendAllText(Main, string.Concat(lines));

    private void Subagent(string agentId, string toolUseId, params string[] lines)
    {
        var folder = Path.Combine(Path.GetDirectoryName(Main)!, Session, "subagents");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, $"agent-{agentId}.meta.json"), JsonSerializer.Serialize(new { agentType = "Explore", description = "找用法", toolUseId, spawnDepth = 1 }));
        File.AppendAllText(Path.Combine(folder, $"agent-{agentId}.jsonl"), string.Concat(lines));
    }

    private static List<string> Shown(TranscriptPart? part) => [.. part!.Events.Select(e => e.Event switch
    {
        UserText u => "user " + u.Text,
        AssistantText t => "text " + t.Text,
        ToolCalled c => "tool " + c.ToolName,
        ToolResult r => (r.IsError ? "error " : "result ") + r.Content,
        _ => e.Event.GetType().Name,
    })];

    [Fact]
    [Trait("AC", "roles.reader")]
    public void WhatItKnows_IsThere_WithItsTime_AndTheRestIsSkipped()
    {
        Append(
            Line(new { type = "mode", mode = "default" }),
            User("Draw v5."),
            User("a hook said something", isMeta: true),
            Line(new { type = "attachment", timestamp = At, attachment = new { type = "hook_success" } }),
            Line(new { type = "something-of-next-year", timestamp = At, message = "text" }),
            "not json at all\n",
            "[1,2]\n",
            Line(new { type = "assistant", timestamp = At }),
            Line(new { type = "assistant", timestamp = At, message = new { content = new object[] { new { type = "thinking", thinking = "hm" }, new { type = "new-block" }, 7 } } }),
            Line(new { type = "user", timestamp = At, message = new { content = new object[] { new { type = "tool_result" } } } }),
            Tool("t1", "Read", new { file_path = "a.md" }),
            Result("t1", "# A"),
            Text("The buttons wrap.", "2026-12-28T01:02:03.000Z"));

        var part = _reader.ReadNew(Session);

        Assert.Equal(["user Draw v5.", "tool Read", "result # A", "text The buttons wrap."], Shown(part));
        Assert.Equal((true, false), (part!.IsFromStart, part.IsCut));
        Assert.Equal(new DateTimeOffset(2026, 12, 28, 1, 2, 3, TimeSpan.Zero), part.Events[^1].At);
        Assert.All(part.Events, e => Assert.Equal(Guid.Parse(Session), e.Event.SessionId));
    }

    [Fact]
    [Trait("AC", "roles.reader")]
    public void ALineThatIsStillBeingWritten_ComesWithTheNextRead()
    {
        var line = Encoding.UTF8.GetBytes(Text("第二句話"));
        Append(Text("one"));
        using (var file = new FileStream(Main, FileMode.Append))
        {
            // Ends inside a character of three bytes.
            file.Write(line, 0, line.Length - 9);
        }

        Assert.Equal(["text one"], Shown(_reader.ReadNew(Session)));
        using (var file = new FileStream(Main, FileMode.Append))
        {
            file.Write(line, line.Length - 9, 9);
        }

        var second = _reader.ReadNew(Session);
        Assert.Equal(["text 第二句話"], Shown(second));
        Assert.False(second!.IsFromStart);
        Assert.Empty(_reader.ReadNew(Session)!.Events);
    }

    [Fact]
    [Trait("AC", "roles.reader")]
    public void OfALongFile_OnlyTheEndIsRead_AndItSaysSo()
    {
        var filler = new string('x', 1000);
        Append([.. Enumerable.Range(1, 3000).Select(n => Text($"{n} {filler}"))]);
        Assert.True(new FileInfo(Main).Length > ClaudeTranscriptReader.MaxFirstRead);

        var part = _reader.ReadNew(Session);

        Assert.Equal((true, true), (part!.IsFromStart, part.IsCut));
        Assert.StartsWith("text 3000 ", Shown(part)[^1], StringComparison.Ordinal);
        Assert.InRange(part.Events.Count, 1000, 2100);
        Append(Text("next"));
        Assert.Equal(["text next"], Shown(_reader.ReadNew(Session)));
    }

    [Fact]
    [Trait("AC", "roles.reader")]
    public void AFileThatGotShorter_IsReadAgain()
    {
        Append(Text("one"), Text("two"));
        _reader.ReadNew(Session);
        File.WriteAllText(Main, Text("new"));

        var part = _reader.ReadNew(Session);

        Assert.Equal(["text new"], Shown(part));
        Assert.True(part!.IsFromStart);
    }

    [Fact]
    [Trait("AC", "roles.reader")]
    public void WhileClaudeWrites_AndBeforeItDid()
    {
        Assert.Null(_reader.ReadNew(Session));

        using var writer = new FileStream(Main, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        writer.Write(Encoding.UTF8.GetBytes(Text("one")));
        writer.Flush();
        Assert.Equal(["text one"], Shown(_reader.ReadNew(Session)));
    }

    [Fact]
    [Trait("AC", "roles.reader")]
    public void WhatItsSubagentWrote_IsInTheConversationOfThatCall()
    {
        Append(User("go"), Tool("x", "Agent", new { description = "找用法", subagent_type = "Explore", prompt = "Find." }));
        Subagent("a1", "x", User("Find."), Tool("t9", "Grep", new { pattern = "Steps" }), Result("t9", "6 lines"), Text("找到 6 處。"));

        var hub = new ForgeHub(null);
        hub.Apply(new RepositoryOpened(Repo, Now));
        hub.Apply(new WorkspacesListed([Ws("w1") with { Sessions = new ListedSessions([new ListedSession(Session, AgentActivity.Running, Now) { Role = "lead" }]) }], Now));
        hub.Apply(new TranscriptRead(Session, _reader.ReadNew(Session)!, Now));

        var read = hub.State.ReadTranscripts[Session];
        Assert.Empty(read.Entries.OfType<AgentMessage>());
        var run = Assert.Single(read.Agents);
        Assert.Collection(
            run.Conversation.Entries,
            e => Assert.Equal("Find.", Assert.IsType<DeveloperMessage>(e).Text),
            e => Assert.Equal(("Grep", "6 lines"), (Assert.IsType<ToolCallEntry>(e).Name, ((ToolCallEntry)e).Output)),
            e => Assert.Equal("找到 6 處。", Assert.IsType<AgentMessage>(e).Text));
    }
}
