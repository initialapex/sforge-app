using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Hub;

/// <summary>
/// Keeps the app's conversations on disk (history-files decision): <c>&lt;data folder&gt;\sessions\&lt;id&gt;\session.json</c> and
/// <c>events.jsonl</c>, one line per conversation input, without the text pieces. After the first successful list of a
/// repository, the current one or another one of the open group, it restores that repository's sessions into the hub; a session whose workspace a successful list of its
/// repository no longer has loses its folder. A chat keeps its folder until the developer deletes it (keep-chats).
/// </summary>
/// <remarks>
/// The hub's thread only queues the inputs. Every file access, and every restore into the hub, runs on one ordered
/// queue, so a write never races a delete and the hub is never called from inside its own change.
/// </remarks>
public sealed class SessionHistory : IDisposable
{
    private const string RecordFile = "session.json";
    private const string EventsFile = "events.jsonl";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { NameTheKinds } },
    };

    private readonly ForgeHub _hub;
    private readonly string _folder;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private Task _queue = Task.CompletedTask;

    // Used on the queue only.
    private readonly Dictionary<Guid, Record> _records = [];
    private readonly Dictionary<string, Guid> _prompts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _restored = new(StringComparer.OrdinalIgnoreCase);

    public SessionHistory(ForgeHub hub, string dataRoot, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(dataRoot);
        _hub = hub;
        _folder = Path.Combine(dataRoot, "sessions");
        _time = time;
        hub.Changed += OnHubChanged;
    }

    /// <summary>Completes when everything the hub raised so far is written, restored, or deleted.</summary>
    public Task FlushAsync()
    {
        lock (_gate)
        {
            return _queue;
        }
    }

    public void Dispose() => _hub.Changed -= OnHubChanged;

    private void OnHubChanged(object? sender, HubChangedEventArgs e)
    {
        var state = e.State;
        Action? work = e.Input switch
        {
            WorkspacesListed listed when state.RepositoryPath is not null && !listed.IsLate(state) => () =>
            {
                Link([.. e.Changes.OfType<ChatLinked>()]);
                Follow(state);
            },
            RepositoryRead { Loaded: true } read when state.Others.ContainsKey(read.Repository) => () =>
            {
                Link([.. e.Changes.OfType<ChatLinked>()]);
                Follow(state.In(read.Repository)!);
            },
            AgentSessionOpened opened => () => Open(opened, state),
            ChatHidden hidden => () => Append(hidden.SessionId, hidden),
            PendingTaskRemoved removed => () => Append(removed.SessionId, removed),
            TaskDispatched dispatched => () => Append(dispatched.SessionId, dispatched),
            ChatDeleted deleted => () => Forget(deleted.SessionId),
            AgentSessionEnded ended => () => Append(ended.SessionId, ended),
            AgentFailureDismissed dismissed => () => Append(dismissed.SessionId, dismissed),
            AgentPauseDismissed dismissed => () => Append(dismissed.SessionId, dismissed),
            AgentStoppedByDeveloper stopped => () => Append(stopped.SessionId, stopped),
            MessageSent sent => () => Append(sent.SessionId, sent),
            PermissionRequested requested => () =>
            {
                _prompts[requested.Ask.RequestId] = requested.Ask.SessionId;
                Append(requested.Ask.SessionId, requested);
            },
            PermissionResolved resolved => () =>
            {
                if (_prompts.Remove(resolved.RequestId, out var session))
                {
                    Append(session, resolved);
                }
            },
            ChatEventReceived { Event: not (TextDelta or SessionStarted or SubagentsChanged or BackgroundCommandsChanged) } received => () =>
            {
                Append(received.Event.SessionId, received);

                // link-on-enter: a chat linked by entering its worktree restores linked, also before any hook wrote.
                Link([.. e.Changes.OfType<ChatLinked>()]);
                if (received.Event is TurnCompleted turn && _records.TryGetValue(turn.SessionId, out var record))
                {
                    Save(turn.SessionId, record with { LastTotalCostUsd = turn.TotalCostUsd });
                }
            },
            _ => null,
        };
        if (work is not null)
        {
            Enqueue(work);
        }
    }

    private void Enqueue(Action work)
    {
        lock (_gate)
        {
            _queue = _queue.ContinueWith(_ => Run(work), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    // The history is a convenience: a full disk or a file in use loses a line, never the conversation in the app.
    private static void Run(Action work)
    {
        try
        {
            work();
        }
        catch (Exception e)
        {
            Trace.TraceWarning($"The session history could not be kept: {e.Message}");
        }
    }

    private void Open(AgentSessionOpened opened, HubState state)
    {
        if (!_records.ContainsKey(opened.SessionId))
        {
            if ((opened.Repository ?? state.RepositoryPath) is not { } repository)
            {
                return;
            }

            var path = opened.WorkingDirectory ?? state.In(repository)?.Workspaces.FirstOrDefault(w => w.Id == opened.WorkspaceId)?.Path ?? string.Empty;
            Save(opened.SessionId, new Record(Normalize(repository), opened.WorkspaceId ?? string.Empty, "lead", opened.Name, path, null)
            {
                IsChat = opened.IsChat,
                IsNewTask = opened.IsNewTask,
            });
        }

        Append(opened.SessionId, opened);
    }

    private void Save(Guid id, Record record)
    {
        _records[id] = record;
        Directory.CreateDirectory(FolderOf(id));
        File.WriteAllText(Path.Combine(FolderOf(id), RecordFile), JsonSerializer.Serialize(record, Json));
    }

    // A linked chat restores as its workspace's conversation.
    private void Link(IReadOnlyList<ChatLinked> links)
    {
        foreach (var link in links)
        {
            if (_records.TryGetValue(link.SessionId, out var record))
            {
                Save(link.SessionId, record with { WorkspaceId = link.WorkspaceId });
            }
        }
    }

    // A deleted chat: its late events find no record, so they do not bring the folder back.
    private void Forget(Guid id)
    {
        _records.Remove(id);
        Delete(id);
    }

    // A session whose folder was deleted has no record any more, so its late events do not bring the folder back.
    private void Append(Guid id, HubInput input)
    {
        if (_records.ContainsKey(id))
        {
            File.AppendAllText(Path.Combine(FolderOf(id), EventsFile), JsonSerializer.Serialize(input, Json) + "\n");
        }
    }

    // A successful list of the repository: its earlier sessions come back once, and those of ended workspaces go; a chat
    // stays, also one whose workspace ended (keep-chats).
    private void Follow(HubState state)
    {
        var repository = Normalize(state.RepositoryPath!);
        var restore = new List<Guid>();
        if (_restored.Add(repository))
        {
            foreach (var (id, record) in ReadRecords(repository))
            {
                if (_records.TryAdd(id, record))
                {
                    restore.Add(id);
                }
            }
        }

        var listed = state.Workspaces.Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var (id, record) in _records.Where(r => SameRepository(r.Value, repository) && !r.Value.IsChat && !listed.Contains(r.Value.WorkspaceId)).ToList())
        {
            _records.Remove(id);
            restore.Remove(id);
            Run(() => Delete(id));
        }

        foreach (var id in restore)
        {
            Run(() => Restore(id, _records[id], state.RepositoryPath!));
        }
    }

    private List<(Guid Id, Record Record)> ReadRecords(string repository)
    {
        var records = new List<(Guid, Record)>();
        if (!Directory.Exists(_folder))
        {
            return records;
        }

        foreach (var folder in Directory.EnumerateDirectories(_folder))
        {
            var file = Path.Combine(folder, RecordFile);
            if (Guid.TryParse(Path.GetFileName(folder), out var id) && File.Exists(file))
            {
                Run(() =>
                {
                    if (JsonSerializer.Deserialize<Record>(File.ReadAllText(file), Json) is { } record && SameRepository(record, repository))
                    {
                        records.Add((id, record));
                    }
                });
            }
        }

        return records;
    }

    // The hub gets the repository as it spells it itself.
    private void Restore(Guid id, Record record, string repository)
    {
        var file = Path.Combine(FolderOf(id), EventsFile);
        var text = File.Exists(file) ? File.ReadAllText(file) : string.Empty;
        if (text.Length > 0 && !text.EndsWith('\n'))
        {
            // The app ended while it wrote the last line: the next one must not continue it.
            File.AppendAllText(file, "\n");
        }

        var inputs = new List<HubInput>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                if (JsonSerializer.Deserialize<HubInput>(line, Json) is { } input)
                {
                    inputs.Add(input);
                }
            }
            catch (Exception e) when (e is JsonException or NotSupportedException)
            {
                // A cut-off or unknown line: the others still make the conversation.
            }
        }

        var workspaceId = record.WorkspaceId.Length > 0 ? record.WorkspaceId : null;
        _hub.Apply(new SessionRestored(id, workspaceId, record.Name, inputs, inputs.Count > 0 ? inputs[^1].At : _time.GetUtcNow())
        {
            Repository = repository,
            IsChat = record.IsChat,
            WorkingDirectory = record.IsChat ? record.WorkingDirectory : null,
            IsNewTask = record.IsNewTask,
        });
    }

    // The record goes first: whatever else cannot be deleted (mcp.json while claude still runs) is never restored.
    private void Delete(Guid id)
    {
        var folder = FolderOf(id);
        if (!Directory.Exists(folder))
        {
            return;
        }

        File.Delete(Path.Combine(folder, RecordFile));
        File.Delete(Path.Combine(folder, EventsFile));
        Directory.Delete(folder, recursive: true);
    }

    private string FolderOf(Guid id) => Path.Combine(_folder, id.ToString());

    private static string Normalize(string repository) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(repository));

    private static bool SameRepository(Record record, string repository) =>
        string.Equals(record.Repository, repository, StringComparison.OrdinalIgnoreCase);

    // The names of the lines' kinds: they are in the developer's files, so they do not follow the type names.
    private static void NameTheKinds(JsonTypeInfo type)
    {
        if (type.Type == typeof(HubInput))
        {
            type.PolymorphismOptions = new JsonPolymorphismOptions
            {
                TypeDiscriminatorPropertyName = "type",
                DerivedTypes =
                {
                    new JsonDerivedType(typeof(AgentSessionOpened), "opened"),
                    new JsonDerivedType(typeof(AgentSessionEnded), "ended"),
                    new JsonDerivedType(typeof(AgentFailureDismissed), "dismissed"),
                    new JsonDerivedType(typeof(AgentPauseDismissed), "pauseDismissed"),
                    new JsonDerivedType(typeof(AgentStoppedByDeveloper), "agentStopped"),
                    new JsonDerivedType(typeof(MessageSent), "message"),
                    new JsonDerivedType(typeof(ChatEventReceived), "chat"),
                    new JsonDerivedType(typeof(PermissionRequested), "permission"),
                    new JsonDerivedType(typeof(PermissionResolved), "answer"),
                    new JsonDerivedType(typeof(ChatHidden), "hidden"),
                    new JsonDerivedType(typeof(PendingTaskRemoved), "pendingRemoved"),
                    new JsonDerivedType(typeof(TaskDispatched), "dispatched"),
                },
            };
        }
        else if (type.Type == typeof(ChatEvent))
        {
            type.PolymorphismOptions = new JsonPolymorphismOptions
            {
                TypeDiscriminatorPropertyName = "type",
                DerivedTypes =
                {
                    new JsonDerivedType(typeof(SessionInitialized), "init"),
                    new JsonDerivedType(typeof(AssistantText), "text"),
                    new JsonDerivedType(typeof(ToolCalled), "tool"),
                    new JsonDerivedType(typeof(ToolResult), "result"),
                    new JsonDerivedType(typeof(TurnCompleted), "turn"),
                    new JsonDerivedType(typeof(UsageLimitReached), "limit"),
                    new JsonDerivedType(typeof(PermissionModeChanged), "mode"),
                    new JsonDerivedType(typeof(SubagentEnded), "subagentEnded"),
                    new JsonDerivedType(typeof(UserText), "userText"),
                    new JsonDerivedType(typeof(AgentTaskStarted), "agentStarted"),
                    new JsonDerivedType(typeof(AgentTaskEnded), "agentEnded"),
                    new JsonDerivedType(typeof(WorktreeEntered), "worktree"),
                    new JsonDerivedType(typeof(WakeupScheduled), "wakeup"),
                    new JsonDerivedType(typeof(WakeupCancelled), "wakeupCancelled"),
                },
            };
        }
    }

    /// <summary>
    /// What <c>session.json</c> holds; the session's id is its folder's name. <see cref="WorkspaceId"/> is empty for a chat
    /// without a workspace; a chat's <see cref="WorkingDirectory"/> is its own folder, the repository's root.
    /// </summary>
    private sealed record Record(string Repository, string WorkspaceId, string Role, string Name, string WorkingDirectory, decimal? LastTotalCostUsd)
    {
        public bool IsChat { get; init; }

        /// <summary>A chat started from the workspaces page to open a new task (pending-model); false in older records.</summary>
        public bool IsNewTask { get; init; }
    }
}
