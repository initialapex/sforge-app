using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace Sforge.App.Core.Instance;

/// <summary>What a start asks the app to open; both null only shows the window.</summary>
public sealed record LaunchRequest(string? Repo, string? Group);

/// <summary>What became of a start.</summary>
public enum InstanceOutcome
{
    /// <summary>This is the only app of the data folder: it goes on.</summary>
    First,

    /// <summary>The app that runs already took the request: this one ends.</summary>
    HandedOver,

    /// <summary>The developer kept the older version: this one ends.</summary>
    Canceled,
}

/// <summary>
/// Keeps one app per data folder (single-instance decision). A later start hands its request to the app that runs; a
/// newer version first asks whether to end an older one (old-version-running decision).
/// </summary>
/// <remarks>
/// One named pipe is both the lock and the channel. Only one process can hold the first instance of its name, Windows
/// frees it when that process ends in any way, and no thread owns it. Each connection carries one message and one reply,
/// so an app that waits for its developer's answer keeps nobody else waiting.
/// </remarks>
public sealed class AppInstance(string dataRoot, string version) : IDisposable
{
    private const string AskKind = "ask";
    private const string OpenKind = "open";
    private const string EndKind = "end";

    // A client that is killed or hangs halfway must not keep the next one out.
    private static readonly TimeSpan ExchangeLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ConnectLimit = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(15);

    // An app that ends gives its turns 5 s and its sessions 15 s.
    private static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    private readonly string _pipe = PipeNameOf(dataRoot);
    private readonly CancellationTokenSource _closing = new();
    private readonly object _gate = new();
    private NamedPipeServerStream? _server;
    private volatile bool _isEnding;
    private bool _disposed;

    public string DataRoot { get; } = dataRoot;

    public string Version { get; } = version;

    /// <summary>How many agents work in this app, for the question of a newer version; called on any thread.</summary>
    public Func<int> AgentsAtWork { get; set; } = () => 0;

    /// <summary>A later start asked this app to open something; raised on any thread.</summary>
    public event EventHandler<LaunchRequest>? Requested;

    /// <summary>A newer version takes over: this app must end and dispose this object; raised on any thread.</summary>
    public event EventHandler? EndRequested;

    /// <param name="request">What this start opens; it goes to the app that runs, if one does.</param>
    /// <param name="endOlder">Asks the developer whether to end the older version, in which that many agents work.</param>
    /// <exception cref="TimeoutException">Another app has the data folder and does not answer, or does not end.</exception>
    public async Task<InstanceOutcome> StartAsync(LaunchRequest request, Func<int, Task<bool>> endOlder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(endOlder);
        var waited = Stopwatch.StartNew();
        while (!TryBecomeFirst())
        {
            if (await SendAsync(new Message(AskKind), cancellationToken).ConfigureAwait(false) is not { } running)
            {
                // It has just ended, or it does not answer.
                await PauseAsync(waited, AnswerLimit, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (running.IsEnding)
            {
                await WaitForEndAsync(cancellationToken).ConfigureAwait(false);
                return InstanceOutcome.First;
            }

            if (AppVersion.Compare(Version, running.Version) <= 0)
            {
                if (await SendAsync(new Message(OpenKind, request.Repo, request.Group), cancellationToken).ConfigureAwait(false) is { IsEnding: false })
                {
                    return InstanceOutcome.HandedOver;
                }

                continue;
            }

            if (!await endOlder(running.Agents).ConfigureAwait(false))
            {
                return InstanceOutcome.Canceled;
            }

            // No reply: the older one ended while the developer read the question.
            if (await SendAsync(new Message(EndKind), cancellationToken).ConfigureAwait(false) is not null)
            {
                await WaitForEndAsync(cancellationToken).ConfigureAwait(false);
                return InstanceOutcome.First;
            }

            waited.Restart();
        }

        return InstanceOutcome.First;
    }

    /// <summary>This app has begun to end: a start from now on waits for the data folder instead of handing over.</summary>
    public void BeginEnd() => _isEnding = true;

    /// <summary>Gives the data folder free for the next start.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _closing.Cancel();
            _server?.Dispose();
        }
    }

    // One name per Windows user and folder, however the folder is written.
    private static string PipeNameOf(string dataRoot)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataRoot);
        using var user = WindowsIdentity.GetCurrent();
        return "sforge-app-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user.User?.Value + "|" + FolderKeyOf(dataRoot))))[..32];
    }

    /// <summary>The same text for one folder, however it is written.</summary>
    internal static string FolderKeyOf(string dataRoot) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataRoot)).ToUpperInvariant();

    private static async Task PauseAsync(Stopwatch waited, TimeSpan limit, CancellationToken cancellationToken)
    {
        if (waited.Elapsed > limit)
        {
            throw new TimeoutException("Another sforge-app uses this data folder and does not answer.");
        }

        await Task.Delay(Pause, cancellationToken).ConfigureAwait(false);
    }

    private async Task WaitForEndAsync(CancellationToken cancellationToken)
    {
        var waited = Stopwatch.StartNew();
        while (!TryBecomeFirst())
        {
            await PauseAsync(waited, EndLimit, cancellationToken).ConfigureAwait(false);
        }
    }

    private bool TryBecomeFirst()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_server is not null)
            {
                return true;
            }

            try
            {
                _server = new NamedPipeServerStream(
                    _pipe,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException)
            {
                // Another app has the name.
                return false;
            }

            var server = _server;
            _ = Task.Run(() => ServeAsync(server));
            return true;
        }
    }

    private async Task ServeAsync(NamedPipeServerStream server)
    {
        while (!_closing.IsCancellationRequested)
        {
            try
            {
                await server.WaitForConnectionAsync(_closing.Token).ConfigureAwait(false);
                await AnswerAsync(server).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // A client that left or wrote nonsense, or this app ends. The name stays this app's.
            }

            try
            {
                server.Disconnect();
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
            {
                // It is not connected any more, or this app ends.
                await Task.Delay(Pause).ConfigureAwait(false);
            }
        }
    }

    private async Task AnswerAsync(NamedPipeServerStream server)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        limit.CancelAfter(ExchangeLimit);
        var message = await ReadAsync<Message>(server, limit.Token).ConfigureAwait(false);
        var isEnding = _isEnding;
        await WriteAsync(server, new Reply(Version, AgentsAtWork(), isEnding), limit.Token).ConfigureAwait(false);

        // Off this loop: a handler may take its time, or dispose this object.
        if (message?.Kind == OpenKind && !isEnding)
        {
            _ = Task.Run(() => Requested?.Invoke(this, new LaunchRequest(message.Repo, message.Group)));
        }
        else if (message?.Kind == EndKind && !isEnding)
        {
            _isEnding = true;
            _ = Task.Run(() => EndRequested?.Invoke(this, EventArgs.Empty));
        }

        // Disconnecting drops what the client has not read yet, so it closes first.
        await server.ReadAsync(new byte[1], limit.Token).ConfigureAwait(false);
    }

    // The reply of the app that runs; null when none answers.
    private async Task<Reply?> SendAsync(Message message, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ExchangeLimit);
        try
        {
            await using var client = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await client.ConnectAsync(ConnectLimit, limit.Token).ConfigureAwait(false);
            await WriteAsync(client, message, limit.Token).ConfigureAwait(false);
            return await ReadAsync<Reply>(client, limit.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException or JsonException
            || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private static async Task WriteAsync<T>(PipeStream pipe, T value, CancellationToken cancellationToken) =>
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value) + "\n"), cancellationToken).ConfigureAwait(false);

    private static async Task<T?> ReadAsync<T>(PipeStream pipe, CancellationToken cancellationToken)
        where T : class
    {
        using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
        return await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line ? JsonSerializer.Deserialize<T>(line) : null;
    }

    private sealed record Message(string Kind, string? Repo = null, string? Group = null);

    private sealed record Reply(string Version, int Agents, bool IsEnding);
}
