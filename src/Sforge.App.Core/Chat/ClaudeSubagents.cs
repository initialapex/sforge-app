using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;

namespace Sforge.App.Core.Chat;

/// <summary>
/// The background subagents that still run in a session the app did not start, read from its Claude Code transcript
/// (terminal-sessions and transcript-lines decisions).
/// </summary>
public interface IClaudeSubagents
{
    /// <summary>The running subagents of session <paramref name="sessionId"/>, oldest first; empty when none runs or the transcript is missing.</summary>
    IReadOnlyList<RunningSubagent> Running(string sessionId);
}

/// <summary>
/// Reads <c>&lt;claude config dir&gt;/projects/*/&lt;id&gt;.jsonl</c>: an async-launched Agent call starts a subagent, a
/// task-notification with its tool-use id ends it, and one whose own transcript
/// (<c>&lt;id&gt;/subagents/agent-&lt;agentId&gt;.jsonl</c>) has not changed for <see cref="StaleAfter"/> no longer counts.
/// Each read takes only the bytes added since the last one. A launched subagent without its own transcript counts until
/// <see cref="StaleAfter"/> after its launch.
/// </summary>
public sealed class ClaudeSubagents : IClaudeSubagents
{
    /// <summary>A subagent whose transcript has not changed for this long is taken as gone with its killed session.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);

    private const string GeneralPurpose = "general-purpose";

    private readonly IEnvironmentSource _environment;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly Dictionary<string, Reading> _readings = new(StringComparer.OrdinalIgnoreCase);

    public ClaudeSubagents(IEnvironmentSource environment, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(time);
        _environment = environment;
        _time = time;
    }

    public IReadOnlyList<RunningSubagent> Running(string sessionId)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);
        lock (_gate)
        {
            if (!_readings.TryGetValue(sessionId, out var reading) || !File.Exists(reading.Path))
            {
                if (ClaudeTranscripts.PathOf(_environment, sessionId) is not { } path)
                {
                    _readings.Remove(sessionId);
                    return [];
                }

                reading = new Reading(path);
                _readings[sessionId] = reading;
            }

            try
            {
                reading.ReadNew();
            }
            catch (IOException)
            {
                // Claude Code is writing it or it went away: the next read tries again from the same place.
            }
            catch (UnauthorizedAccessException)
            {
            }

            var now = _time.GetUtcNow();
            var folder = Path.Combine(Path.GetDirectoryName(reading.Path)!, Path.GetFileNameWithoutExtension(reading.Path), "subagents");
            return [.. reading.Launched.Values.Where(s => IsAlive(Path.Combine(folder, "agent-" + s.Id + ".jsonl"), s.StartedAt, now))];
        }
    }

    // Its own transcript changed within StaleAfter; without one, it was launched within StaleAfter.
    private static bool IsAlive(string transcript, DateTimeOffset? launchedAt, DateTimeOffset now)
    {
        DateTimeOffset? last = File.Exists(transcript) ? new DateTimeOffset(File.GetLastWriteTimeUtc(transcript), TimeSpan.Zero) : launchedAt;
        return last is { } at && now - at < StaleAfter;
    }

    // One session's transcript as far as it was read: the launched subagents that have not ended, in launch order.
    private sealed class Reading(string path)
    {
        // Small enough to stay out of the large object heap; it grows only for a line that is longer.
        private const int PartSize = 64 * 1024;

        private readonly Dictionary<string, (string? Type, string? Description)> _agentCalls = new(StringComparer.Ordinal);
        private long _offset;

        public string Path { get; } = path;

        /// <summary>The running subagents by the tool-use id of their Agent call, in launch order.</summary>
        public OrderedDictionary<string, RunningSubagent> Launched { get; } = new(StringComparer.Ordinal);

        // Reads the whole lines added since the last read; a line still being written is read next time. The first read goes
        // through the whole transcript, which may have tens of megabytes, and holds one part of it at a time.
        public void ReadNew()
        {
            using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length < _offset)
            {
                // Rewritten from the start: read it again.
                _offset = 0;
                _agentCalls.Clear();
                Launched.Clear();
            }

            stream.Seek(_offset, SeekOrigin.Begin);
            if (stream.Length == _offset)
            {
                return;
            }

            // The buffer begins with the held bytes of a line whose end was not read yet.
            var buffer = new byte[Math.Min(stream.Length - _offset, PartSize)];
            var held = 0;
            while (stream.Read(buffer, held, buffer.Length - held) is > 0 and var read)
            {
                var filled = held + read;
                var start = 0;
                for (var from = held; Array.IndexOf(buffer, (byte)'\n', from, filled - from) is >= 0 and var end; from = start)
                {
                    var line = buffer.AsMemory(start, end - start);
                    start = end + 1;
                    _offset += line.Length + 1;
                    Read(line);
                }

                held = filled - start;
                Buffer.BlockCopy(buffer, start, buffer, 0, held);
                if (held == buffer.Length)
                {
                    Array.Resize(ref buffer, buffer.Length * 2);
                }
            }
        }

        private void Read(ReadOnlyMemory<byte> line)
        {
            if (line.Span.Trim(" \t\r"u8).IsEmpty)
            {
                return;
            }

            JsonDocument document;
            try
            {
                // Decoding replaces invalid bytes, which the parser would refuse only once their text is asked for.
                document = Utf8.IsValid(line.Span) ? JsonDocument.Parse(line) : JsonDocument.Parse(Encoding.UTF8.GetString(line.Span));
            }
            catch (JsonException)
            {
                return;
            }

            using (document)
            {
                var root = document.RootElement;
                switch (StringOf(root, "type"))
                {
                    case "assistant":
                        foreach (var call in Blocks(root).Where(b => StringOf(b, "type") == "tool_use" && StringOf(b, "name") is "Agent" or "Task"))
                        {
                            if (StringOf(call, "id") is { } id)
                            {
                                var input = PropertyOf(call, "input");
                                _agentCalls[id] = (input is { } i ? StringOf(i, "subagent_type") : null, input is { } d ? StringOf(d, "description") : null);
                            }
                        }

                        break;

                    case "user" when PropertyOf(root, "toolUseResult") is { } result
                        && PropertyOf(result, "isAsync") is { ValueKind: JsonValueKind.True }
                        && StringOf(result, "status") == "async_launched"
                        && StringOf(result, "agentId") is { Length: > 0 } agentId:
                        foreach (var toolUseId in Blocks(root).Where(b => StringOf(b, "type") == "tool_result").Select(b => StringOf(b, "tool_use_id")).OfType<string>())
                        {
                            _agentCalls.Remove(toolUseId, out var call);
                            var startedAt = StringOf(root, "timestamp") is { } stamp
                                && DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
                                    ? at
                                    : (DateTimeOffset?)null;
                            Launched.TryAdd(toolUseId, new RunningSubagent(
                                agentId, call.Type ?? GeneralPurpose, StringOf(result, "description") ?? call.Description ?? string.Empty, startedAt));
                        }

                        break;

                    case "queue-operation" when StringOf(root, "content") is { } content
                        && content.Contains("<task-notification>", StringComparison.Ordinal)
                        && Between(content, "<tool-use-id>", "</tool-use-id>") is { } ended:
                        Launched.Remove(ended);
                        break;
                }
            }
        }

        private static string? Between(string text, string open, string close)
        {
            var start = text.IndexOf(open, StringComparison.Ordinal);
            var end = start < 0 ? -1 : text.IndexOf(close, start + open.Length, StringComparison.Ordinal);
            return end < 0 ? null : text[(start + open.Length)..end].Trim();
        }

        private static IEnumerable<JsonElement> Blocks(JsonElement line) =>
            PropertyOf(line, "message") is { } message && PropertyOf(message, "content") is { ValueKind: JsonValueKind.Array } content
                ? content.EnumerateArray().Where(b => b.ValueKind == JsonValueKind.Object)
                : [];

        private static JsonElement? PropertyOf(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;

        private static string? StringOf(JsonElement element, string name) =>
            PropertyOf(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    }
}
