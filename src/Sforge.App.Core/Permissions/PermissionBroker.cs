using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Permissions;

/// <summary>
/// The app's end of permission prompts (APP-22): a named pipe open to the current user only, where each running
/// permission tool (<c>sforge-app.exe --mcp-permission</c>) hands over one request at a time. For Bash and PowerShell
/// commands it asks <c>sforge guard --json</c> for reasons and risk, raises <see cref="PermissionAsked"/>, and returns
/// the developer's <see cref="Answer"/> to the tool. A request whose tool disconnects first raises
/// <see cref="PermissionWithdrawn"/>.
/// </summary>
public sealed class PermissionBroker(string pipeName, IProcessRunner runner, TimeSpan guardTimeout) : IPermissionRegistry, IAsyncDisposable
{
    public string PipeName { get; } = pipeName;

    public event EventHandler<PermissionAsked>? PermissionAsked;

    public event EventHandler<PermissionWithdrawn>? PermissionWithdrawn;

    /// <summary>The pipe of the app running as <paramref name="processId"/>.</summary>
    public static string PipeNameFor(int processId) => $"sforge-app-permission-{processId}";

    /// <summary>Starts listening on the pipe.</summary>
    public void Start() => throw new NotImplementedException();

    /// <summary>Answers a waiting request; false when it is unknown, already answered, or withdrawn.</summary>
    public bool Answer(string requestId, PermissionAnswer answer) => throw new NotImplementedException();

    public void Register(Guid sessionId, string workingDirectory, string sforgeExe) => throw new NotImplementedException();

    public void Unregister(Guid sessionId) => throw new NotImplementedException();

    public ValueTask DisposeAsync() => throw new NotImplementedException();

    // Keeps the analyzers quiet about the stub's unused parameters; the implementation uses them.
    internal IProcessRunner Runner => runner;

    internal TimeSpan GuardTimeout => guardTimeout;

    internal void RaiseForStub(PermissionAsked asked, PermissionWithdrawn withdrawn)
    {
        PermissionAsked?.Invoke(this, asked);
        PermissionWithdrawn?.Invoke(this, withdrawn);
    }
}
