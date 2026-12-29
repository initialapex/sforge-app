using System.Globalization;
using System.Text;
using System.Text.Json;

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

    private const string MetaSuffix = ".meta.json";

    private readonly IEnvironmentSource _environment;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly Dictionary<string, Session> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public ClaudeTranscriptReader(IEnvironmentSource environment, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(environment);
        _time = time ?? TimeProvider.System;
        _environment = environment;
    }

    public TranscriptPart? ReadNew(string sessionId)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);
        if (!Guid.TryParse(sessionId, out var id))
        {
            return null;
        }

        lock (_gate)
        {
            var session = _sessions.GetValueOrDefault(sessionId);
            if (session?.IsAsLeft != true)
            {
                // Not read yet, or its file moved, went away or was written again.
                _sessions.Remove(sessionId);
                if (ClaudeTranscripts.PathOf(_environment, sessionId) is not { } path)
                {
                    return null;
                }

                session = new Session(id, path, _time);
            }

            var part = session.ReadNew();
            _sessions[sessionId] = session;
            return part;
        }
    }

    // One session as far as it was read: its own file, and those of the subagents whose call was read or is before the cut.
    private sealed class Session(Guid id, string path, TimeProvider time)
    {
        private readonly TailFile _main = new(path);
        private readonly string _folder = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path), "subagents");
        private readonly HashSet<string> _calls = new(StringComparer.Ordinal);
        private readonly Dictionary<string, TailFile> _agents = new(StringComparer.Ordinal);

        private readonly Dictionary<string, Meta> _metas = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>False when one of the files is gone or shorter than what was read of it.</summary>
        public bool IsAsLeft => _main.IsAsLeft && _agents.Values.All(a => a.IsAsLeft);

        public TranscriptPart ReadNew()
        {
            var events = new List<TimedEvent>();
            var cut = new List<string>();
            var isFromStart = Read(_main, null, events) && _main.IsFirstRead;
            foreach (var (call, file) in _agents)
            {
                ReadAgent(call, file);
            }

            ReadFound();
            if (isFromStart && _main.IsCut)
            {
                // Their calls come before everything else, because the ends of agents are among it.
                var calls = new List<TimedEvent>();
                foreach (var (meta, file, startedAt) in RunningBeforeCut())
                {
                    // One of these may have started this one: its call was read meanwhile.
                    if (_calls.Add(meta.Call!))
                    {
                        calls.AddRange(CallOf(meta, startedAt));
                        _agents[meta.Call!] = file;
                        ReadAgent(meta.Call!, file);
                        ReadFound();
                    }
                }

                events.InsertRange(0, calls);
            }

            return new TranscriptPart(events, isFromStart, _main.IsCut) { CutAgents = cut };

            // A subagent may have started others, whose calls are in its file.
            void ReadFound()
            {
                for (var found = FindAgents(); found.Count > 0; found = FindAgents())
                {
                    foreach (var (call, file) in found)
                    {
                        _agents[call] = file;
                        ReadAgent(call, file);
                    }
                }
            }

            void ReadAgent(string call, TailFile file)
            {
                if (Read(file, call, events) && file is { IsFirstRead: true, IsCut: true })
                {
                    cut.Add(call);
                }
            }
        }

        // The files of the calls that were read and whose own file was not found before.
        private List<(string Call, TailFile File)> FindAgents()
        {
            if (_calls.Count == _agents.Count)
            {
                return [];
            }

            ReadMetas();
            return [.. _metas.Values
                .Where(m => m.Call is { } call && _calls.Contains(call) && !_agents.ContainsKey(call))
                .DistinctBy(m => m.Call)
                .Where(m => File.Exists(m.Transcript))
                .Select(m => (m.Call!, new TailFile(m.Transcript)))];
        }

        private void ReadMetas()
        {
            if (!Directory.Exists(_folder))
            {
                return;
            }

            foreach (var meta in Directory.EnumerateFiles(_folder, "agent-*" + MetaSuffix).Where(m => !_metas.ContainsKey(m)))
            {
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllBytes(meta));
                    var root = document.RootElement;
                    _metas[meta] = new Meta(
                        ClaudeLine.StringOf(root, "toolUseId"),
                        meta[..^MetaSuffix.Length] + ".jsonl",
                        ClaudeLine.StringOf(root, "agentType"),
                        ClaudeLine.StringOf(root, "description"),
                        ClaudeLine.StringOf(root, "requestShape") == "background",
                        ClaudeLine.BoolOf(root, "finished"),
                        ClaudeLine.StringOf(root, "parentAgentId"));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
                {
                    // It is being written: the next read tries again.
                }
            }
        }

        // The subagents that still run and whose call is in the part of the session's file that was left out, oldest first.
        private List<(Meta Meta, TailFile File, DateTimeOffset StartedAt)> RunningBeforeCut()
        {
            ReadMetas();
            List<(Meta, TailFile, DateTimeOffset StartedAt)> running = [];
            foreach (var meta in _metas.Values.Where(m => !string.IsNullOrEmpty(m.Call) && !m.IsFinished && !_calls.Contains(m.Call)).DistinctBy(m => m.Call))
            {
                try
                {
                    if (File.Exists(meta.Transcript)
                        && time.GetUtcNow() - File.GetLastWriteTimeUtc(meta.Transcript) < ClaudeSubagents.StaleAfter
                        && !HasAnswered(new TailFile(meta.Transcript).ReadLines()))
                    {
                        running.Add((meta, new TailFile(meta.Transcript), StartOf(meta.Transcript)));
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Nobody can tell whether it runs.
                }
            }

            return [.. running.OrderBy(r => r.StartedAt)];
        }

        // The events that its call and the launch would have given.
        private IEnumerable<TimedEvent> CallOf(Meta meta, DateTimeOffset at)
        {
            var input = JsonSerializer.SerializeToElement(new { subagent_type = meta.Type, description = meta.Description });
            var parent = _metas.FirstOrDefault(m => meta.ParentId is not null && Path.GetFileName(m.Key) == $"agent-{meta.ParentId}{MetaSuffix}").Value?.Call;
            parent = parent is not null && _calls.Contains(parent) ? parent : null;
            yield return new(new ToolCalled(id, meta.Call!, "Agent", input) { ParentToolUseId = parent }, at);
            if (meta.IsBackground)
            {
                yield return new(new ToolResult(id, meta.Call!, string.Empty, false) { ParentToolUseId = parent, Background = true }, at);
            }
        }

        // True when the last thing in it is an answer that ended the turn.
        private static bool HasAnswered(IReadOnlyList<string> lines)
        {
            foreach (var line in lines.Reverse())
            {
                try
                {
                    using var document = JsonDocument.Parse(line);
                    var type = ClaudeLine.StringOf(document.RootElement, "type");
                    if (type is "assistant" or "user")
                    {
                        return type == "assistant" && ClaudeLine.PropertyOf(document.RootElement, "message") is { } message
                            && ClaudeLine.StringOf(message, "stop_reason") is "end_turn" or "stop_sequence";
                    }
                }
                catch (JsonException)
                {
                    // As in Read.
                }
            }

            return false;
        }

        // The time of its first line, also of a long file.
        private static DateTimeOffset StartOf(string transcript)
        {
            using var reader = new StreamReader(new FileStream(transcript, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            try
            {
                using var document = JsonDocument.Parse(reader.ReadLine() ?? string.Empty);
                if (DateTimeOffset.TryParse(ClaudeLine.StringOf(document.RootElement, "timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
                {
                    return at;
                }
            }
            catch (JsonException)
            {
                // The file has no time of its own.
            }

            return new DateTimeOffset(File.GetCreationTimeUtc(transcript), TimeSpan.Zero);
        }

        // False when the file could not be read now; the next read goes on from the same place.
        private bool Read(TailFile file, string? parent, List<TimedEvent> events)
        {
            IReadOnlyList<string> lines;
            try
            {
                lines = file.ReadLines();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }

            foreach (var line in lines)
            {
                try
                {
                    using var document = JsonDocument.Parse(line);
                    var root = document.RootElement;
                    if (DateTimeOffset.TryParse(ClaudeLine.StringOf(root, "timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
                    {
                        file.LastAt = at;
                    }

                    foreach (var e in EventsOf(root, parent))
                    {
                        if (e is ToolCalled { ToolName: "Agent" or "Task", ToolUseId: { Length: > 0 } call })
                        {
                            _calls.Add(call);
                        }

                        events.Add(new TimedEvent(e, file.LastAt));
                    }
                }
                catch (JsonException)
                {
                    // Not a line of JSON, or the end of one that began before the part that is read.
                }
            }

            return true;
        }

        private IEnumerable<ChatEvent> EventsOf(JsonElement line, string? parent)
        {
            // Older versions wrote what subagents did into the main file, without the call that started them.
            if (parent is null && ClaudeLine.BoolOf(line, "isSidechain"))
            {
                return [];
            }

            return ClaudeLine.StringOf(line, "type") switch
            {
                "assistant" => ClaudeLine.AssistantEvents(line, id, parent),
                "user" => ResultsOf(line, parent).Concat(EndOf(ClaudeLine.PropertyOf(line, "message") is { } m ? ClaudeLine.StringOf(m, "content") : null)).Concat(ClaudeLine.UserTexts(line, id, parent)),
                "queue-operation" => EndOf(ClaudeLine.StringOf(line, "content")),
                _ => [],
            };
        }

        private IEnumerable<ChatEvent> ResultsOf(JsonElement line, string? parent) =>
            from block in ClaudeLine.ContentBlocks(line)
            where ClaudeLine.StringOf(block, "type") == "tool_result"
            let call = ClaudeLine.StringOf(block, "tool_use_id")
            where call is not null
            select new ToolResult(id, call, ClaudeLine.ToolResultText(block), ClaudeLine.BoolOf(block, "is_error"))
            {
                ParentToolUseId = parent,
                Background = ClaudeLine.ResultOf(line) is { } result && ClaudeLine.BoolOf(result, "isAsync"),
            };

        // How a background agent ended, which Claude Code writes as a message to whoever started it.
        private IEnumerable<ChatEvent> EndOf(string? text) =>
            text?.TrimStart().StartsWith("<task-notification>", StringComparison.Ordinal) == true
                && ClaudeLine.Between(text, "<tool-use-id>", "</tool-use-id>") is { } call
                && ClaudeLine.Between(text, "<status>", "</status>") is { } status
                    ? [new SubagentEnded(id, call, status)]
                    : [];
    }

    // What Claude Code keeps of a subagent beside its transcript: the call that started it, and the agent that made that call.
    private sealed record Meta(string? Call, string Transcript, string? Type, string? Description, bool IsBackground, bool IsFinished, string? ParentId);

    // A file that grows, read by whole lines from where the last read ended.
    private sealed class TailFile(string path)
    {
        private long? _offset;

        /// <summary>True while its first read that worked is the last one.</summary>
        public bool IsFirstRead { get; private set; }

        /// <summary>True when what is before the last <see cref="MaxFirstRead"/> bytes of the first read was left out.</summary>
        public bool IsCut { get; private set; }

        /// <summary>The time of the last line that has one.</summary>
        public DateTimeOffset LastAt { get; set; }

        public bool IsAsLeft => new FileInfo(path) is { Exists: true } file && file.Length >= (_offset ?? 0);

        public IReadOnlyList<string> ReadLines()
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var length = stream.Length;
            var start = _offset ?? Math.Max(0, length - MaxFirstRead);
            stream.Seek(start, SeekOrigin.Begin);
            var bytes = new byte[Math.Max(0, length - start)];
            stream.ReadExactly(bytes);
            IsFirstRead = _offset is null;
            if (IsFirstRead)
            {
                IsCut = start > 0;
                LastAt = new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
            }

            // A line that is still being written is read next time, also when it ends inside a character.
            var end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
            _offset = start + end;
            return Encoding.UTF8.GetString(bytes, 0, end).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
    }
}
