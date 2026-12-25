using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Permissions;

/// <summary>
/// The app's end of permission prompts (APP-22): a named pipe open to the current user only, where each running
/// permission tool (<c>sforge-app.exe --mcp-permission</c>) hands over one request at a time. For Bash and PowerShell
/// commands it asks <c>sforge guard --json</c> for reasons and risk, raises <see cref="PermissionAsked"/>, and returns
/// the developer's <see cref="Answer"/> to the tool. A request whose tool disconnects first raises
/// <see cref="PermissionWithdrawn"/>. An <c>open_task</c> call comes the same way and goes to <see cref="Tasks"/>.
/// </summary>
public sealed class PermissionBroker(string pipeName, IProcessRunner runner, TimeSpan guardTimeout) : IPermissionRegistry, IPermissionEvents, IAsyncDisposable
{
    internal const string UnknownSessionMessage = "This session was not started by this sforge-app.";

    private const string NoTasksMessage = "This sforge-app cannot open tasks.";

    // How long the broker waits, after it wrote the answer, for the tool to read it and hang up.
    private static readonly TimeSpan AnswerReadGrace = TimeSpan.FromSeconds(5);

    private readonly ConcurrentDictionary<Guid, (string WorkingDirectory, string SforgeExe)> _sessions = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<PermissionAnswer>> _waiting = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<NamedPipeServerStream, Task> _connections = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private Task? _acceptLoop;
    private bool _disposed;

    public string PipeName { get; } = pipeName;

    /// <summary>Opens the tasks that agents ask for with <c>open_task</c>; null refuses them.</summary>
    public ITaskOpener? Tasks { get; set; }

    public event EventHandler<PermissionAsked>? PermissionAsked;

    public event EventHandler<PermissionWithdrawn>? PermissionWithdrawn;

    /// <summary>The pipe of the app running as <paramref name="processId"/>.</summary>
    public static string PipeNameFor(int processId) => $"sforge-app-permission-{processId}";

    /// <summary>Starts listening on the pipe.</summary>
    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_acceptLoop is not null)
            {
                return;
            }

            // The first instance exists when Start returns, so a tool can connect at once.
            var first = CreateServer();
            _acceptLoop = Task.Run(() => AcceptLoopAsync(first, _stop.Token), CancellationToken.None);
        }
    }

    /// <summary>Answers a waiting request; false when it is unknown, already answered, or withdrawn.</summary>
    public bool Answer(string requestId, PermissionAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return _waiting.TryRemove(requestId, out var waiting) && waiting.TrySetResult(answer);
    }

    public void Register(Guid sessionId, string workingDirectory, string sforgeExe) =>
        _sessions[sessionId] = (workingDirectory, sforgeExe);

    public void Unregister(Guid sessionId) => _sessions.TryRemove(sessionId, out _);

    public async ValueTask DisposeAsync()
    {
        Task? loop;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            loop = _acceptLoop;
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        foreach (var connection in _connections.Keys)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }

        try
        {
            await Task.WhenAll([.. _connections.Values, loop ?? Task.CompletedTask]).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The loops end by cancellation.
        }

        _waiting.Clear();
        _stop.Dispose();
    }

    // One rule: the current user may do everything; nobody else is named, so nobody else may connect.
    private NamedPipeServerStream CreateServer()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
    }

    private async Task AcceptLoopAsync(NamedPipeServerStream server, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                try
                {
                    await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    // A client that went away while connecting: listen again on a fresh instance.
                    await server.DisposeAsync().ConfigureAwait(false);
                    server = CreateServer();
                    continue;
                }

                var connected = server;
                server = CreateServer();
                var handling = HandleAsync(connected, cancellationToken);
                _connections[connected] = handling;
                if (handling.IsCompleted)
                {
                    // It ended before it was listed; its own removal ran too early.
                    _connections.TryRemove(connected, out _);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The broker is disposed.
        }
        finally
        {
            await server.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task HandleAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        // Let WaitForConnectionAsync's loop go on before this connection does any work.
        await Task.Yield();
        try
        {
            using var reader = new StreamReader(pipe, PermissionWire.Encoding, false, 4096, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, PermissionWire.Encoding, 4096, leaveOpen: true);
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (PermissionWire.ReadOpenTask(line) is { } openTask)
            {
                // A call that claude cancels meanwhile still opens the task: its lead may run already, and the developer sees it.
                await PermissionWire.WriteAsync(writer, await OpenTaskAsync(openTask, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
                await WaitForReadAsync(WaitForHangUpAsync(reader, cancellationToken), cancellationToken).ConfigureAwait(false);
                return;
            }

            var request = PermissionWire.ReadRequest(line);
            if (request is null)
            {
                // Closed without a request, or not a request: nothing to answer.
                return;
            }

            if (!_sessions.TryGetValue(request.SessionId, out var session))
            {
                await PermissionWire.WriteAsync(writer, new PermissionWire.Reply(false, UnknownSessionMessage), cancellationToken).ConfigureAwait(false);
                return;
            }

            // open-task-allowed: the developer confirmed the split in the conversation already.
            if (request.ToolName == OpenTaskTool.ClaudeName)
            {
                await PermissionWire.WriteAsync(writer, new PermissionWire.Reply(true, null), cancellationToken).ConfigureAwait(false);
                await WaitForReadAsync(WaitForHangUpAsync(reader, cancellationToken), cancellationToken).ConfigureAwait(false);
                return;
            }

            var (risk, findings, note) = await JudgeAsync(request, session.WorkingDirectory, session.SforgeExe, cancellationToken).ConfigureAwait(false);
            var requestId = Guid.NewGuid().ToString("N");
            var waiting = new TaskCompletionSource<PermissionAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting[requestId] = waiting;

            // The tool hangs up when claude cancels the call; that ends this read.
            var hungUp = WaitForHangUpAsync(reader, cancellationToken);
            PermissionAsked?.Invoke(this, new PermissionAsked(
                request.SessionId, requestId, request.ToolName, request.ToolUseId, request.Input, risk, findings, note)
            {
                // An AskUserQuestion prompt is answered, never allowed for the session (ask-no-permission).
                SessionRule = AskUserQuestion.Read(request.ToolName, request.Input) is null ? SessionRules.For(request.ToolName, request.Input, risk) : null,
                WorkingDirectory = session.WorkingDirectory,
            });

            if (await Task.WhenAny(waiting.Task, hungUp).ConfigureAwait(false) == hungUp && _waiting.TryRemove(requestId, out _))
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    PermissionWithdrawn?.Invoke(this, new PermissionWithdrawn(request.SessionId, requestId));
                }

                return;
            }

            var answer = await waiting.Task.ConfigureAwait(false);
            await PermissionWire.WriteAsync(writer, new PermissionWire.Reply(answer.Allow, answer.Message, answer.Allow ? answer.Rule : null, answer.Allow ? answer.Answers : null), cancellationToken).ConfigureAwait(false);
            await WaitForReadAsync(hungUp, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The tool went away or the broker is disposed.
        }
        finally
        {
            _connections.TryRemove(pipe, out _);
            await pipe.DisposeAsync().ConfigureAwait(false);
        }
    }

    private Task<OpenTaskResult> OpenTaskAsync(PermissionWire.OpenTaskRequest request, CancellationToken cancellationToken) =>
        !_sessions.ContainsKey(request.SessionId) ? Task.FromResult(new OpenTaskResult(null, null, UnknownSessionMessage))
        : Tasks is not { } tasks ? Task.FromResult(new OpenTaskResult(null, null, NoTasksMessage))
        : tasks.OpenTaskAsync(request.SessionId, request.OpenTask, request.Repository, cancellationToken);

    // The pipe closes only after the tool has read the answer and hung up (or a short grace).
    private static Task WaitForReadAsync(Task hungUp, CancellationToken cancellationToken) =>
        Task.WhenAny(hungUp, Task.Delay(AnswerReadGrace, cancellationToken));

    private static async Task WaitForHangUpAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        try
        {
            while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is not null)
            {
                // A tool sends one request; anything more is ignored.
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // A broken pipe is a hang-up too.
        }
    }

    // guard judges command lines only: Bash and PowerShell carry one in input.command. Whatever else asks is Unchecked, so
    // the card never looks like one that guard allowed (unchecked-tools).
    private async Task<(PermissionRisk Risk, IReadOnlyList<GuardFinding> Findings, string? Note)> JudgeAsync(
        PermissionWire.Request request, string workingDirectory, string sforgeExe, CancellationToken cancellationToken)
    {
        if (request.ToolName is not ("Bash" or "PowerShell")
            || request.Input.ValueKind != JsonValueKind.Object
            || !request.Input.TryGetProperty("command", out var commandElement)
            || commandElement.ValueKind != JsonValueKind.String)
        {
            // A question is answered, not allowed: it has nothing to check.
            return (AskUserQuestion.Read(request.ToolName, request.Input) is null ? PermissionRisk.Unchecked : PermissionRisk.Normal, [], null);
        }

        var cli = new SforgeCli(sforgeExe, runner, guardTimeout);
        var run = await cli.RunAsync(null, ["guard", "--command", commandElement.GetString()!, "--cwd", workingDirectory], cancellationToken).ConfigureAwait(false);
        var data = run.Status == CliStatus.Ok ? run.Value!.Data : null;
        var decision = data is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty("decision", out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
        return decision switch
        {
            "ask" => (PermissionRisk.Risky, Findings(data!.Value), null),
            "allow" => (PermissionRisk.Normal, [], null),

            // Without guard's verdict the safe default is the one that makes the developer read. The note is the error as it
            // came; the interface says what it means in its own language.
            _ => (PermissionRisk.Risky, [], run.Message),
        };
    }

    private static List<GuardFinding> Findings(JsonElement data) =>
        data.TryGetProperty("findings", out var findings) && findings.ValueKind == JsonValueKind.Array
            ? [.. findings.EnumerateArray()
                .Where(f => f.ValueKind == JsonValueKind.Object)
                .Select(f => new GuardFinding(Text(f, "rule"), Text(f, "reason")))]
            : [];

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
}

/// <summary>
/// What the permission tool and the broker say on the pipe: one JSON line each way. The tool sends a
/// <see cref="Request"/> and the broker answers with one <see cref="Reply"/>, or an <see cref="OpenTaskRequest"/> that an
/// <see cref="OpenTaskResult"/> answers.
/// </summary>
internal static class PermissionWire
{
    public static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Request? ReadRequest(string? line) => Read<Request>(line) is { ToolName: not null } request ? request : null;

    /// <summary>Null for a permission request: it has no <see cref="OpenTaskRequest.OpenTask"/>.</summary>
    public static OpenTaskRequest? ReadOpenTask(string? line) => Read<OpenTaskRequest>(line) is { OpenTask: not null } request ? request : null;

    public static OpenTaskResult? ReadOpenTaskResult(string? line) => Read<OpenTaskResult>(line);

    public static Reply? ReadReply(string? line) => Read<Reply>(line);

    public static async Task WriteAsync<T>(StreamWriter writer, T message, CancellationToken cancellationToken)
    {
        await writer.WriteAsync((JsonSerializer.Serialize(message, Json) + "\n").AsMemory(), cancellationToken).ConfigureAwait(false);
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static T? Read<T>(string? line)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(line, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public sealed record Request(Guid SessionId, string ToolName, string? ToolUseId, JsonElement Input);

    /// <summary>A call of <c>open_task</c>; <see cref="OpenTask"/> is the task's request.</summary>
    public sealed record OpenTaskRequest(Guid SessionId, string OpenTask, string? Repository);

    /// <summary>
    /// The answer; <see cref="Rule"/> goes with an allow for the rest of the session, <see cref="Answers"/> with the
    /// allow that answers an AskUserQuestion call.
    /// </summary>
    public sealed record Reply(bool Allow, string? Message, SessionRule? Rule = null, IReadOnlyDictionary<string, string>? Answers = null);
}
