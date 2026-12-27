using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Messages;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Chat;

/// <summary>
/// One <c>claude -p</c> process in stream-json mode (APP-22). One background reader turns claude's stdout lines into
/// <see cref="ChatEvent"/>s in the order claude printed them; when both outputs have ended and the process has
/// exited, the session unregisters from permission prompts and raises <see cref="SessionEnded"/>.
/// </summary>
internal sealed class ClaudeSession(
    ClaudeSessionSpec spec,
    ClaudeLaunchSettings settings,
    IInteractiveProcessStarter starter,
    IEnvironmentSource environment,
    IPermissionRegistry permissions,
    TimeProvider time) : IClaudeSession
{
    private static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(5);

    // How long a set_permission_mode request waits for claude's control_response (live-switch).
    private static readonly TimeSpan ControlAnswerTimeout = TimeSpan.FromSeconds(10);

    // Enough of stderr to show why claude ended, without keeping a long run's output.
    private const int StdErrTailLength = 4096;

    private const string NotRunningReason = "claude is not running";
    private const string NoAnswerReason = "claude did not answer within 10 s";
    private const string EndedReason = "claude ended before it answered";

    private readonly object _gate = new();
    private readonly SemaphoreSlim _stdinLock = new(1, 1);
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IInteractiveProcess? _process;
    private Task<int>? _exit;
    private Task? _stop;
    private volatile bool _stopped;

    // The set_permission_mode requests that wait for claude's answer, by request_id: the mode asked for, and the answer
    // (null for success, else claude's error).
    private readonly ConcurrentDictionary<string, (PermissionMode Mode, TaskCompletionSource<string?> Answer)> _modeSets = new(StringComparer.Ordinal);

    // Set by an interrupt, taken by the next result: that turn ended because of it, or had already finished.
    private bool _interrupting;

    // The session's total cost before the next result line; null when a resumed session's total is unknown.
    private decimal? _previousTotal = spec.LastTotalCostUsd;

    // The background subagents that run or wait for a command, oldest first; only the stdout reader touches it and the
    // fields below (stream-lines decision).
    private List<RunningSubagent> _subagents = [];

    // The lead's calls whose subagent or command runs in the background, with its task id, until it ends (row-shape
    // decision).
    private readonly Dictionary<string, string> _backgroundCalls = new(StringComparer.Ordinal);

    // Every subagent that claude listed as working, by task id: a waiting one is only named.
    private readonly Dictionary<string, RunningSubagent> _known = new(StringComparer.Ordinal);

    // The subagents that ended their turn and wait to be woken (waiting-source decision).
    private HashSet<string> _waiting = new(StringComparer.Ordinal);

    // True once claude sent waiting_task_ids.
    private bool _namesWaiting;

    // The running background tasks of subagents, oldest first; Command is null for one that is no command.
    private List<(string Id, string Parent, string? Command)> _children = [];

    // The lead's own commands, oldest first, and which of them ended (lead-command-end decision).
    private List<BackgroundCommand> _commands = [];
    private readonly HashSet<string> _endedCommands = new(StringComparer.Ordinal);

    public Guid SessionId => spec.SessionId;

    public event EventHandler<ChatEvent>? EventReceived;

    public Task Completion => _completion.Task;

    /// <summary>The claude arguments of <paramref name="spec"/>, in the agreed order, then its extra arguments.</summary>
    internal static List<string> Arguments(ClaudeSessionSpec spec, string mcpConfigPath, string guardSettingsPath) =>
    [
        "-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--include-partial-messages",
        spec.Resume ? "--resume" : "--session-id", (spec.Resume ? spec.ResumeId : null) ?? spec.SessionId.ToString(),
        "--name", spec.Name,
        "--mcp-config", mcpConfigPath,
        "--settings", guardSettingsPath,
        "--permission-prompt-tool", ClaudeSessionLauncher.PermissionPromptTool,
        "--permission-mode", spec.PermissionMode.ToCliValue(),
        .. spec.Model is { } model ? ["--model", model] : Array.Empty<string>(),
        .. spec.ExtraArguments,
    ];

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_process is not null || _stop is not null)
            {
                throw new InvalidOperationException("The session was already started.");
            }
        }

        var configPath = await WriteMcpConfigAsync(cancellationToken).ConfigureAwait(false);
        var guardPath = await WriteGuardSettingsAsync(cancellationToken).ConfigureAwait(false);

        var env = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in environment.GetCurrent())
        {
            env[name] = value;
        }

        ClaudeProcessEnvironment.RemoveHostVariables(env, environment.GetPersistentNames());

        permissions.Register(spec.SessionId, spec.WorkingDirectory, spec.SforgeExe);
        IInteractiveProcess process;
        try
        {
            process = starter.Start(new InteractiveProcessRequest(settings.ClaudeExe, Arguments(spec, configPath, guardPath), spec.WorkingDirectory, env));
        }
        catch
        {
            permissions.Unregister(spec.SessionId);
            throw;
        }

        lock (_gate)
        {
            _process = process;
            _exit = process.WaitForExitAsync(CancellationToken.None);
        }

        Raise(new SessionStarted(spec.SessionId, spec.Resume));
        _ = Task.Run(() => RunAsync(process), CancellationToken.None);
    }

    public async Task SendAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        var process = _process;
        if (process is null || _stopped || Completion.IsCompleted)
        {
            throw new InvalidOperationException("The session is not running.");
        }

        var content = await ImagesOfAsync(text, cancellationToken).ConfigureAwait(false);
        content.Add(new JsonObject { ["type"] = "text", ["text"] = text });
        var line = new JsonObject
        {
            ["type"] = "user",
            ["message"] = new JsonObject
            {
                ["role"] = "user",
                ["content"] = content,
            },
        }.ToJsonString();

        await WriteLineAsync(process, line, cancellationToken).ConfigureAwait(false);
    }

    // The content of the pictures the message names (image-transport): claude drops a larger one that it only gets as an
    // @ path, without an error. One that is gone or cannot be read is left out; its path is still in the text.
    private static async Task<JsonArray> ImagesOfAsync(string text, CancellationToken cancellationToken)
    {
        var images = new JsonArray();
        foreach (var image in MessageFormat.Parse(text).Attachments.Where(a => a.Kind == AttachmentKind.Image))
        {
            if (MediaTypeOf(image.Path) is not { } mediaType)
            {
                continue;
            }

            try
            {
                var bytes = await File.ReadAllBytesAsync(image.Path, cancellationToken).ConfigureAwait(false);
                images.Add(new JsonObject
                {
                    ["type"] = "image",
                    ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = mediaType, ["data"] = Convert.ToBase64String(bytes) },
                });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The text goes without it.
            }
        }

        return images;
    }

    private static string? MediaTypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        _ => null,
    };

    public async Task InterruptAsync(CancellationToken cancellationToken = default)
    {
        var process = _process;
        if (process is null || _stopped || Completion.IsCompleted)
        {
            return;
        }

        var line = new JsonObject
        {
            ["type"] = "control_request",
            ["request_id"] = Guid.NewGuid().ToString(),
            ["request"] = new JsonObject { ["subtype"] = "interrupt" },
        }.ToJsonString();

        Volatile.Write(ref _interrupting, true);
        try
        {
            await WriteLineAsync(process, line, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // claude ended meanwhile: there is no turn left to interrupt.
        }
    }

    public async Task SetPermissionModeAsync(PermissionMode mode, CancellationToken cancellationToken = default)
    {
        var process = _process;
        if (process is null || _stopped || Completion.IsCompleted)
        {
            throw new PermissionModeException(PermissionModeFailure.NotRunning, NotRunningReason);
        }

        var requestId = Guid.NewGuid().ToString();
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _modeSets[requestId] = (mode, answer);
        try
        {
            // Armed before the request leaves, so the 10 s count from the moment claude can read it.
            using var cancelWait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var timeout = Task.Delay(ControlAnswerTimeout, time, cancelWait.Token);
            var line = new JsonObject
            {
                ["type"] = "control_request",
                ["request_id"] = requestId,
                ["request"] = new JsonObject { ["subtype"] = "set_permission_mode", ["mode"] = mode.ToCliValue() },
            }.ToJsonString();
            try
            {
                await WriteLineAsync(process, line, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                throw new PermissionModeException(PermissionModeFailure.NotRunning, NotRunningReason, e);
            }

            if (await Task.WhenAny(answer.Task, timeout).ConfigureAwait(false) != answer.Task)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new PermissionModeException(PermissionModeFailure.NoAnswer, NoAnswerReason);
            }

            await cancelWait.CancelAsync().ConfigureAwait(false);

            // The reader raised PermissionModeChanged before it gave the answer; the end of claude answers EndedReason.
            if (await answer.Task.ConfigureAwait(false) is { } error)
            {
                throw ReferenceEquals(error, EndedReason)
                    ? new PermissionModeException(PermissionModeFailure.NotRunning, error)
                    : new PermissionModeException(PermissionModeFailure.Refused, error);
            }
        }
        finally
        {
            _modeSets.TryRemove(requestId, out _);
        }
    }

    public Task StopTaskAsync(string taskId, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    private async Task WriteLineAsync(IInteractiveProcess process, string line, CancellationToken cancellationToken)
    {
        await _stdinLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // One stream-json line per message; "\n" rather than WriteLine so the line ends the same everywhere.
            await process.StandardInput.WriteAsync(line + "\n").ConfigureAwait(false);
            await process.StandardInput.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _stdinLock.Release();
        }
    }

    public Task StopAsync()
    {
        lock (_gate)
        {
            if (_process is null || _exit is null)
            {
                // Never started: nothing runs, and a later start is refused.
                _stop ??= Task.CompletedTask;
                return _stop;
            }

            var process = _process;
            var exit = _exit;
            return _stop ??= Task.Run(() => StopCoreAsync(process, exit));
        }
    }

    private async Task StopCoreAsync(IInteractiveProcess process, Task<int> exit)
    {
        if (Completion.IsCompleted)
        {
            return;
        }

        _stopped = true;
        await _stdinLock.WaitAsync().ConfigureAwait(false);
        try
        {
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // claude already closed its end.
        }
        catch (ObjectDisposedException)
        {
            // The process ended and its streams are gone.
        }
        finally
        {
            _stdinLock.Release();
        }

        using var cancelGrace = new CancellationTokenSource();
        var grace = Task.Delay(StopGrace, time, cancelGrace.Token);
        if (await Task.WhenAny(exit, grace).ConfigureAwait(false) != exit)
        {
            process.KillTree();
        }

        await cancelGrace.CancelAsync().ConfigureAwait(false);
        await Completion.ConfigureAwait(false);
    }

    private async Task<string> WriteMcpConfigAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(settings.DataRoot, "sessions", spec.SessionId.ToString(), "mcp.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var config = new JsonObject
        {
            ["mcpServers"] = new JsonObject
            {
                ["sforge_app"] = new JsonObject
                {
                    ["type"] = "stdio",
                    ["command"] = settings.AppExe,
                    ["args"] = new JsonArray(
                        PermissionMcpServer.ModeArgument, "--pipe", permissions.PipeName, "--session", spec.SessionId.ToString()),
                },
            },
        };
        await File.WriteAllTextAsync(path, config.ToJsonString(), cancellationToken).ConfigureAwait(false);
        return path;
    }

    // The sforge guard as a PreToolUse hook (guard-mechanism decision): in auto mode claude asks the permission tool
    // only when a hook asks, so without this hook a session that runs without the sforge plugin is not guarded.
    // Forward slashes keep the quoted path intact in Claude Code's hook shell on Windows.
    // "|| exit 2" blocks the command when the guard itself cannot run (guard-fail-closed): Claude Code takes every other
    // failing exit code of a hook as a non-blocking error and runs the command unguarded (tried with claude 2.1.353).
    // It does the same when a hook runs into its own time limit, so the guard gets a shorter one. The full path, because
    // Windows has another timeout.exe.
    // It lives next to mcp.json, in the folder WriteMcpConfigAsync made, and goes with it.
    private async Task<string> WriteGuardSettingsAsync(CancellationToken cancellationToken)
    {
        var folder = Path.Combine(settings.DataRoot, "sessions", spec.SessionId.ToString());
        var path = Path.Combine(folder, "settings.json");
        var command = $"/usr/bin/timeout 10 \"{spec.SforgeExe.Replace('\\', '/')}\" hook claude pre-tool-use || exit 2";
        var guard = new JsonObject
        {
            ["hooks"] = new JsonObject
            {
                ["PreToolUse"] = new JsonArray(new JsonObject
                {
                    ["matcher"] = "Bash|PowerShell",
                    ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = command, ["timeout"] = 15 }),
                }),
            },
        };
        if (spec.References.Count > 0)
        {
            await AddReferencesAsync(guard, Path.Combine(folder, "references.md"), cancellationToken).ConfigureAwait(false);
        }

        await File.WriteAllTextAsync(path, guard.ToJsonString(), cancellationToken).ConfigureAwait(false);
        return path;
    }

    // The copies may be read without a question and never edited (reference-rules). The hook tells the agent about them,
    // also after claude compacted the conversation, when a first message would be forgotten (reference-note).
    private async Task AddReferencesAsync(JsonObject guard, string notePath, CancellationToken cancellationToken)
    {
        guard["permissions"] = new JsonObject { ["allow"] = Rules("Read"), ["deny"] = Rules("Edit") };
        guard["hooks"]!["SessionStart"] = new JsonArray(new JsonObject
        {
            ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = $"cat \"{notePath.Replace('\\', '/')}\"" }),
        });
        await File.WriteAllTextAsync(notePath, ReferenceNote(spec.References), cancellationToken).ConfigureAwait(false);

        JsonArray Rules(string tool) => new([.. spec.References.Select(c => (JsonNode)$"{tool}({PatternOf(c.Path)}/**)")]);
    }

    // Two slashes make the pattern an absolute one, and claude writes the drive C: as /c.
    private static string PatternOf(string path)
    {
        var slashes = path.Replace('\\', '/').TrimEnd('/');
        return slashes is [var drive, ':', ..] ? $"//{char.ToLowerInvariant(drive)}{slashes[2..]}" : "/" + slashes;
    }

    private static string ReferenceNote(IReadOnlyList<ReferenceCopy> references)
    {
        var note = new StringBuilder();
        note.Append("# Other repositories you can read\n\n");
        note.Append("The developer groups this repository with the ones below. The app keeps a read-only copy of each for you;\n");
        note.Append("search and read the copies when this task touches what they define or use.\n\n");
        foreach (var copy in references)
        {
            note.Append($"- {copy.Name}: `{copy.Path}`, at {copy.Ref} ({copy.Commit}).\n");
            note.Append($"  The developer's own checkout is `{copy.Source}`: do not read or change it, except that you may read a file the developer marked with @ (or the files of a folder marked so). Change nothing there.\n");
        }

        note.Append("\nThe copies are refreshed when a session starts. The developer's local branches, also unpushed ones, are in\n");
        note.Append($"`refs/remotes/{ReferenceCopies.CheckoutRemote}/*` of each copy (for example `git -C <copy> show {ReferenceCopies.CheckoutRemote}/<branch>:<file>`).\n");
        note.Append("Do not change, commit in, or push from a copy: changes there are lost. When another repository needs a change,\n");
        note.Append("report it to the developer as a task for that repository.\n");
        return note.ToString();
    }

    private async Task RunAsync(IInteractiveProcess process)
    {
        var stderr = ReadTailAsync(process.StandardError);
        await ReadEventsAsync(process.StandardOutput).ConfigureAwait(false);
        var tail = await stderr.ConfigureAwait(false);
        var exitCode = await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);

        permissions.Unregister(spec.SessionId);
        try
        {
            Raise(new SessionEnded(spec.SessionId, _stopped, exitCode, tail));
        }
        finally
        {
            process.Dispose();
            _completion.TrySetResult();
        }
    }

    private async Task ReadEventsAsync(TextReader stdout)
    {
        while (await stdout.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            List<ChatEvent> events;
            (TaskCompletionSource<string?> Answer, string? Error)? modeSet = null;
            try
            {
                using var document = JsonDocument.Parse(line);
                if (StringOf(document.RootElement, "type") == "control_response")
                {
                    modeSet = ModeSetAnswer(document.RootElement, out events);
                }
                else
                {
                    events = Parse(document.RootElement);
                }
            }
            catch (JsonException)
            {
                // Not a stream-json line: skip it and keep reading.
                continue;
            }

            foreach (var e in events)
            {
                Raise(e);
            }

            // After the event, so a caller that awaited the switch finds the new mode already known.
            modeSet?.Answer.TrySetResult(modeSet.Value.Error);
        }

        // claude ended: no switch that still waits will be answered.
        foreach (var (_, (_, answer)) in _modeSets)
        {
            answer.TrySetResult(EndedReason);
        }
    }

    // The answer to a set_permission_mode request of this session; null for other control responses. A success raises
    // PermissionModeChanged.
    private (TaskCompletionSource<string?> Answer, string? Error)? ModeSetAnswer(JsonElement root, out List<ChatEvent> events)
    {
        events = [];
        if (PropertyOf(root, "response") is not { } response
            || StringOf(response, "request_id") is not { } requestId
            || !_modeSets.TryRemove(requestId, out var waiting))
        {
            return null;
        }

        var subtype = StringOf(response, "subtype");
        if (subtype == "success")
        {
            events.Add(new PermissionModeChanged(spec.SessionId, waiting.Mode));
            return (waiting.Answer, null);
        }

        var error = StringOf(response, "error");
        return (waiting.Answer, string.IsNullOrWhiteSpace(error) ? $"claude answered {subtype ?? "without a result"}" : error);
    }

    private static async Task<string> ReadTailAsync(TextReader stderr)
    {
        var tail = new StringBuilder();
        while (await stderr.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            tail.Append(line).Append('\n');
            if (tail.Length > StdErrTailLength)
            {
                tail.Remove(0, tail.Length - StdErrTailLength);
            }
        }

        return tail.ToString();
    }

    /// <summary>The events of one stream-json line; lines of other types raise nothing.</summary>
    private List<ChatEvent> Parse(JsonElement root)
    {
        var id = spec.SessionId;
        var events = new List<ChatEvent>();

        // A subagent's line names the Agent call that started it; the lead's lines carry null (fold-shape decision).
        var parent = StringOf(root, "parent_tool_use_id");
        switch (StringOf(root, "type"))
        {
            case "system" when StringOf(root, "subtype") == "init":
                events.Add(new SessionInitialized(id, StringOf(root, "session_id") ?? string.Empty, StringOf(root, "model")));
                DropEndedCommands(events);
                break;

            case "system":
                TaskLine(root, events);
                break;

            case "stream_event":
                // A subagent's delta must never become the lead's text.
                if (parent is null
                    && PropertyOf(root, "event") is { } streamEvent
                    && StringOf(streamEvent, "type") == "content_block_delta"
                    && PropertyOf(streamEvent, "delta") is { } delta
                    && StringOf(delta, "type") == "text_delta"
                    && StringOf(delta, "text") is { } deltaText)
                {
                    events.Add(new TextDelta(id, deltaText));
                }

                break;

            case "assistant":
                foreach (var block in ContentBlocks(root))
                {
                    switch (StringOf(block, "type"))
                    {
                        case "text" when StringOf(block, "text") is { } text:
                            events.Add(new AssistantText(id, text) { ParentToolUseId = parent });
                            break;
                        case "tool_use":
                            var input = PropertyOf(block, "input")?.Clone() ?? default;
                            events.Add(new ToolCalled(id, StringOf(block, "id") ?? string.Empty, StringOf(block, "name") ?? string.Empty, input) { ParentToolUseId = parent });
                            break;
                    }
                }

                break;

            case "user":
                foreach (var block in ContentBlocks(root).Where(b => StringOf(b, "type") == "tool_result"))
                {
                    var toolUseId = StringOf(block, "tool_use_id") ?? string.Empty;
                    events.Add(new ToolResult(id, toolUseId, ToolResultText(block), BoolOf(block, "is_error"))
                    {
                        ParentToolUseId = parent,
                        Background = parent is null && _backgroundCalls.ContainsKey(toolUseId),
                    });
                }

                // link-on-enter: the lead's EnterWorktree that succeeded names the worktree it entered.
                if (parent is null
                    && !ContentBlocks(root).Any(b => BoolOf(b, "is_error"))
                    && PropertyOf(root, "tool_use_result") is { ValueKind: JsonValueKind.Object } toolResult
                    && StringOf(toolResult, "worktreePath") is { Length: > 0 } worktree)
                {
                    events.Add(new WorktreeEntered(id, worktree));
                }

                break;

            case "rate_limit_event" when PropertyOf(root, "rate_limit_info") is { } limit && StringOf(limit, "status") == "rejected":
                events.Add(new UsageLimitReached(id, StringOf(limit, "rateLimitType"), ResetOf(limit)));
                break;

            case "result":
                DropEndedCommands(events);
                events.Add(Completed(root));
                break;
        }

        return events;
    }

    // In epoch seconds; a number that is no time counts as missing.
    private static DateTimeOffset? ResetOf(JsonElement limit) =>
        PropertyOf(limit, "resetsAt") is { ValueKind: JsonValueKind.Number } at && at.TryGetInt64(out var seconds)
        && seconds > 0 && seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    // background_tasks_changed is the whole list; task_started adds a backgrounded agent or lead's command and
    // task_notification ends one, for a claude that omits the list. Tasks of subagents never count as the lead's
    // (stream-lines decision), but they tell which subagent waits (waiting-source decision).
    private void TaskLine(JsonElement root, List<ChatEvent> events)
    {
        var next = _subagents;
        var id = StringOf(root, "task_id");
        switch (StringOf(root, "subtype"))
        {
            case "background_tasks_changed":
                next = TaskList(root, events);
                break;

            // It comes before the call's result, which it marks as a background launch (row-shape decision).
            case "task_started" when BoolOf(root, "is_backgrounded") && (IsOwnAgent(root) || IsLeadCommand(root)):
                if (StringOf(root, "tool_use_id") is { } call)
                {
                    // A message that woke a waiting subagent has its own row: the row it waited on is over.
                    EndCalls(id!, "completed", events, except: call);
                    _backgroundCalls[call] = id!;
                }

                if (IsLeadCommand(root))
                {
                    if (!_commands.Exists(c => c.Id == id))
                    {
                        SetCommands([.. _commands, CommandOf(root, time.GetUtcNow())], events);
                    }
                }
                else if (_waiting.Remove(id!) || !_subagents.Exists(s => s.Id == id))
                {
                    next = [.. _subagents.Where(s => s.Id != id), SubagentOf(root, time.GetUtcNow())];
                }

                break;

            case "task_notification" when id is not null:
                _children.RemoveAll(c => c.Id == id);
                _endedCommands.Add(id);
                var status = StringOf(root, "status") ?? string.Empty;
                if (status == "completed" && _subagents.Exists(s => s.Id == id) && _children.Exists(c => c.Parent == id))
                {
                    // Only its turn ended: claude wakes it when its command ends (agent-row-end decision).
                    _waiting.Add(id);
                    next = _subagents.ConvertAll(s => s.Id == id ? s with { WaitsFor = CommandOfSubagent(id) } : s);
                }
                else
                {
                    _waiting.Remove(id);
                    EndCalls(id, status, events);
                    next = _subagents.FindAll(s => s.Id != id);
                }

                break;
        }

        if (!next.SequenceEqual(_subagents))
        {
            _subagents = next;
            events.Add(new SubagentsChanged(spec.SessionId, [.. next]));
        }
    }

    // The subagents after a background_tasks_changed line: the ones that work, and the ones that wait.
    private List<RunningSubagent> TaskList(JsonElement root, List<ChatEvent> events)
    {
        List<JsonElement> tasks = PropertyOf(root, "tasks") is { ValueKind: JsonValueKind.Array } array ? [.. array.EnumerateArray()] : [];
        _children = [.. tasks.Where(t => StringOf(t, "task_id") is not null && StringOf(t, "parent_task_id") is not null)
            .OrderBy(t => StartOf(t) ?? DateTimeOffset.MaxValue)
            .Select(t => (StringOf(t, "task_id")!, StringOf(t, "parent_task_id")!, IsShell(t) ? StringOf(t, "description") : null))];

        var working = tasks.Where(IsOwnAgent).Select(t => SubagentOf(t, _known.GetValueOrDefault(StringOf(t, "task_id")!)?.StartedAt)).ToList();
        foreach (var subagent in working)
        {
            _known[subagent.Id] = subagent;
        }

        // claude leaves the field out when nobody waits; one that never sent it may not know it.
        var named = PropertyOf(root, "waiting_task_ids") is { ValueKind: JsonValueKind.Array } ids
            ? ids.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString()!).ToList()
            : null;
        _namesWaiting |= named is not null;
        var waiting = (named ?? (_namesWaiting ? [] : _children.Select(c => c.Parent).Where(_waiting.Contains)))
            .Where(i => _known.ContainsKey(i) && !working.Exists(s => s.Id == i))
            .ToHashSet(StringComparer.Ordinal);

        // One that leaves without being woken gets no notification: it was stopped. Without the field its command's end
        // looks the same, so what it reported itself counts.
        foreach (var gone in _waiting.Where(i => !waiting.Contains(i) && !working.Exists(s => s.Id == i)))
        {
            EndCalls(gone, _namesWaiting ? "stopped" : "completed", events);
        }

        _waiting = waiting;

        List<BackgroundCommand> commands = [.. tasks.Where(IsLeadCommand)
            .Select(t => CommandOf(t, _commands.Find(c => c.Id == StringOf(t, "task_id"))?.StartedAt))];
        var ended = _commands.FindAll(c => !commands.Exists(l => l.Id == c.Id));
        _endedCommands.UnionWith(ended.Select(c => c.Id));
        SetCommands([.. ended.Concat(commands).OrderBy(c => c.StartedAt ?? DateTimeOffset.MaxValue)], events);

        // Its command is not listed any more in the moment before claude wakes it: the text stays.
        return [.. working
            .Concat(waiting.Select(i => _known[i] with { WaitsFor = CommandOfSubagent(i) ?? _subagents.Find(s => s.Id == i)?.WaitsFor }))
            .OrderBy(s => s.StartedAt ?? DateTimeOffset.MaxValue)];
    }

    private string? CommandOfSubagent(string id) => _children.Find(c => c.Parent == id && c.Command is not null).Command;

    private void EndCalls(string task, string status, List<ChatEvent> events, string? except = null)
    {
        foreach (var call in _backgroundCalls.Where(c => c.Value == task && c.Key != except).Select(c => c.Key).ToList())
        {
            _backgroundCalls.Remove(call);
            events.Add(new SubagentEnded(spec.SessionId, call, status));
        }
    }

    private void SetCommands(List<BackgroundCommand> next, List<ChatEvent> events)
    {
        if (!next.SequenceEqual(_commands))
        {
            _commands = next;
            events.Add(new BackgroundCommandsChanged(spec.SessionId, [.. next]));
        }
    }

    // claude goes on, or its turn ends: what ended before it no longer counts (lead-command-end decision).
    private void DropEndedCommands(List<ChatEvent> events)
    {
        SetCommands(_commands.FindAll(c => !_endedCommands.Contains(c.Id)), events);
        _endedCommands.Clear();
    }

    private static bool IsShell(JsonElement task) => StringOf(task, "task_type") == "local_bash";

    private static bool IsLeadCommand(JsonElement task) =>
        IsShell(task) && !BoolOf(task, "owned_by_subagent") && StringOf(task, "parent_task_id") is null && StringOf(task, "task_id") is not null;

    private static BackgroundCommand CommandOf(JsonElement task, DateTimeOffset? knownStart) =>
        new(StringOf(task, "task_id")!, StringOf(task, "description") ?? string.Empty, StartOf(task) ?? knownStart);

    private static bool IsOwnAgent(JsonElement task) =>
        StringOf(task, "task_type") == "local_agent" && !BoolOf(task, "owned_by_subagent") && StringOf(task, "task_id") is not null;

    private static RunningSubagent SubagentOf(JsonElement task, DateTimeOffset? knownStart) =>
        new(
            StringOf(task, "task_id")!,
            StringOf(task, "subagent_type") ?? "general-purpose",
            StringOf(task, "description") ?? string.Empty,
            StartOf(task) ?? knownStart);

    private static DateTimeOffset? StartOf(JsonElement task) =>
        PropertyOf(task, "start_time") is { ValueKind: JsonValueKind.Number } start && start.TryGetInt64(out var ms)
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms)
            : null;

    private TurnCompleted Completed(JsonElement result)
    {
        var total = PropertyOf(result, "total_cost_usd") is { ValueKind: JsonValueKind.Number } cost && cost.TryGetDecimal(out var value)
            ? value
            : (decimal?)null;

        // A turn costs the difference to the previous total; unknown when either total is unknown.
        decimal? turn = total is not null && _previousTotal is not null ? total - _previousTotal : null;
        if (total is not null)
        {
            _previousTotal = total;
        }

        var subtype = StringOf(result, "subtype") ?? string.Empty;
        var interrupting = Interlocked.Exchange(ref _interrupting, false);
        return new TurnCompleted(spec.SessionId, subtype, BoolOf(result, "is_error"), StringOf(result, "result"), total ?? 0m, turn)
        {
            // A turn that finished before the interrupt reached claude ended normally.
            Interrupted = interrupting && subtype == "error_during_execution",

            // claude handled a subagent's notification without a model call (empty-turn decision).
            Empty = PropertyOf(result, "num_turns") is { ValueKind: JsonValueKind.Number } turns && turns.TryGetInt32(out var count) && count == 0
                && PropertyOf(result, "origin") is { } origin && StringOf(origin, "kind") == "task-notification",
        };
    }

    private static IEnumerable<JsonElement> ContentBlocks(JsonElement line) =>
        PropertyOf(line, "message") is { } message && PropertyOf(message, "content") is { ValueKind: JsonValueKind.Array } content
            ? content.EnumerateArray().Where(b => b.ValueKind == JsonValueKind.Object)
            : [];

    // A tool result's content is a string or a list of blocks, of which the text blocks are joined.
    private static string ToolResultText(JsonElement block) =>
        PropertyOf(block, "content") switch
        {
            { ValueKind: JsonValueKind.String } text => text.GetString() ?? string.Empty,
            { ValueKind: JsonValueKind.Array } blocks => string.Join(
                "\n",
                blocks.EnumerateArray().Where(b => b.ValueKind == JsonValueKind.Object && StringOf(b, "type") == "text").Select(b => StringOf(b, "text"))),
            _ => string.Empty,
        };

    private static JsonElement? PropertyOf(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;

    private static string? StringOf(JsonElement element, string name) =>
        PropertyOf(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static bool BoolOf(JsonElement element, string name) =>
        PropertyOf(element, name) is { ValueKind: JsonValueKind.True };

    private void Raise(ChatEvent e) => EventReceived?.Invoke(this, e);
}
