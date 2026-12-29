namespace Sforge.App.Core.Instance;

/// <summary>A process of sforge-app.exe: an app, or the permission tool that a claude started.</summary>
/// <param name="Version">The version of its file; null when it cannot be read.</param>
/// <param name="Arguments">Its command line without the program; null when it cannot be read.</param>
public sealed record AppProcess(int Id, string? Version, IReadOnlyList<string>? Arguments);

/// <summary>The processes of sforge-app.exe in this Windows session.</summary>
public interface IAppProcesses
{
    IReadOnlyList<AppProcess> List();

    /// <summary>Whether the process that <see cref="List"/> gave still runs; a later process with the same id is another one.</summary>
    bool IsRunning(int id);

    /// <summary>Asks the process that <see cref="List"/> gave to end as at a Windows sign-out; nothing when it has ended. Never ends it by force.</summary>
    void RequestEnd(int id);
}
