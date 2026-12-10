using System.Buffers;
using System.IO.Pipelines;
using System.Text;
using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>
/// A claude process that exists only in memory: the test writes its stdout and stderr lines and decides when it
/// exits; everything written to its stdin is recorded.
/// </summary>
public sealed class FakeInteractiveProcess : IInteractiveProcess
{
    private readonly Pipe _stdout = new();
    private readonly Pipe _stderr = new();
    private readonly RecordingWriter _stdin;
    private readonly TaskCompletionSource<int> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _gate = new();

    public FakeInteractiveProcess(bool exitOnStdinClose = true)
    {
        _stdin = new RecordingWriter(() =>
        {
            StdinClosed.TrySetResult();
            if (exitOnStdinClose)
            {
                Exit(0);
            }
        });
        StandardOutput = new StreamReader(_stdout.Reader.AsStream(), new UTF8Encoding(false));
        StandardError = new StreamReader(_stderr.Reader.AsStream(), new UTF8Encoding(false));
    }

    public int Id { get; } = 4242;

    public TextWriter StandardInput => _stdin;

    public TextReader StandardOutput { get; }

    public TextReader StandardError { get; }

    /// <summary>Everything written to stdin so far.</summary>
    public string StdinText => _stdin.Text;

    /// <summary>Completes when the session closes stdin.</summary>
    public TaskCompletionSource StdinClosed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool Killed { get; private set; }

    public bool HasExited => _exit.Task.IsCompleted;

    /// <summary>Prints one line on stdout.</summary>
    public void Emit(string line) => Write(_stdout, line);

    /// <summary>Prints one line on stderr.</summary>
    public void EmitError(string line) => Write(_stderr, line);

    /// <summary>Ends the process with <paramref name="exitCode"/>: both outputs end, then the exit completes.</summary>
    public void Exit(int exitCode)
    {
        lock (_gate)
        {
            if (_exit.Task.IsCompleted)
            {
                return;
            }

            _stdout.Writer.Complete();
            _stderr.Writer.Complete();
            _exit.TrySetResult(exitCode);
        }
    }

    public Task<int> WaitForExitAsync(CancellationToken cancellationToken = default) => _exit.Task.WaitAsync(cancellationToken);

    public void KillTree()
    {
        Killed = true;
        Exit(-1);
    }

    public void Dispose()
    {
    }

    private void Write(Pipe pipe, string line)
    {
        lock (_gate)
        {
            if (_exit.Task.IsCompleted)
            {
                throw new InvalidOperationException("The fake process has exited.");
            }

            pipe.Writer.Write(Encoding.UTF8.GetBytes(line + "\n"));
            pipe.Writer.FlushAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>A stdin that keeps what is written and reports when it is closed.</summary>
    private sealed class RecordingWriter(Action onClose) : TextWriter
    {
        private readonly StringBuilder _text = new();
        private bool _closed;

        public override Encoding Encoding { get; } = new UTF8Encoding(false);

        public string Text
        {
            get
            {
                lock (_text)
                {
                    return _text.ToString();
                }
            }
        }

        public override void Write(char value)
        {
            lock (_text)
            {
                ThrowIfClosed();
                _text.Append(value);
            }
        }

        public override void Write(string? value)
        {
            lock (_text)
            {
                ThrowIfClosed();
                _text.Append(value);
            }
        }

        public override Task WriteAsync(string? value)
        {
            Write(value);
            return Task.CompletedTask;
        }

        public override Task WriteLineAsync(string? value)
        {
            WriteLine(value);
            return Task.CompletedTask;
        }

        public override Task FlushAsync() => Task.CompletedTask;

        protected override void Dispose(bool disposing)
        {
            var first = false;
            lock (_text)
            {
                if (!_closed)
                {
                    _closed = true;
                    first = true;
                }
            }

            if (first)
            {
                onClose();
            }

            base.Dispose(disposing);
        }

        private void ThrowIfClosed()
        {
            if (_closed)
            {
                throw new ObjectDisposedException("stdin");
            }
        }
    }
}

/// <summary>Records each start request and hands out a new <see cref="FakeInteractiveProcess"/>.</summary>
public sealed class FakeInteractiveProcessStarter(bool exitOnStdinClose = true) : IInteractiveProcessStarter
{
    private readonly object _gate = new();

    public List<InteractiveProcessRequest> Requests { get; } = [];

    public List<FakeInteractiveProcess> Processes { get; } = [];

    public FakeInteractiveProcess Last
    {
        get
        {
            lock (_gate)
            {
                return Processes[^1];
            }
        }
    }

    public IInteractiveProcess Start(InteractiveProcessRequest request)
    {
        lock (_gate)
        {
            Requests.Add(request);
            var process = new FakeInteractiveProcess(exitOnStdinClose);
            Processes.Add(process);
            return process;
        }
    }
}

/// <summary>A fixed environment and registry name set.</summary>
public sealed class FakeEnvironmentSource(IReadOnlyDictionary<string, string?> current, IReadOnlySet<string>? persistentNames) : IEnvironmentSource
{
    public IReadOnlyDictionary<string, string?> GetCurrent() => current;

    public IReadOnlySet<string>? GetPersistentNames() => persistentNames;
}

/// <summary>Records which sessions were registered for permission prompts.</summary>
public sealed class FakePermissionRegistry(string pipeName) : Sforge.App.Core.Permissions.IPermissionRegistry
{
    public string PipeName { get; } = pipeName;

    public Dictionary<Guid, (string WorkingDirectory, string SforgeExe)> Registered { get; } = [];

    public List<Guid> Unregistered { get; } = [];

    public void Register(Guid sessionId, string workingDirectory, string sforgeExe)
    {
        lock (Registered)
        {
            Registered[sessionId] = (workingDirectory, sforgeExe);
        }
    }

    public void Unregister(Guid sessionId)
    {
        lock (Registered)
        {
            Unregistered.Add(sessionId);
        }
    }
}
