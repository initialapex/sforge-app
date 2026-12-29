using System.Text.Json;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Review;

namespace Sforge.App.Core.Hub;

/// <summary>The file of a workspace's <c>.sforge</c> folder that an event is about.</summary>
public enum WorkspaceFile
{
    /// <summary><c>req.md</c>.</summary>
    Req,

    /// <summary><c>verify.json</c>, or the app's own <c>check-handoff.json</c>, which is read with it.</summary>
    Verify,

    /// <summary><c>sessions/*.json</c>.</summary>
    Session,
}

/// <summary>
/// The arguments of an event under a workspace's <c>.sforge</c> folder; <see cref="WorkspacePath"/> is the path as
/// given to <see cref="IRepositoryWatcher.Watch"/>. Events of the worktree root carry <see cref="EventArgs.Empty"/>.
/// </summary>
public sealed class WorkspaceFileEventArgs(string workspacePath, WorkspaceFile file) : EventArgs
{
    public string WorkspacePath { get; } = workspacePath;

    public WorkspaceFile File { get; } = file;
}

/// <summary>Tells the workspace source that a workspace may have changed on disk (file-events decision).</summary>
public interface IRepositoryWatcher : IDisposable
{
    /// <summary>Raised on a thread-pool thread for every relevant file event; the source debounces.</summary>
    event EventHandler? Changed;

    /// <summary>Watches the repository's worktree root and the <c>.sforge</c> folder of each workspace path; replaces the previous set.</summary>
    void Watch(string repository, IReadOnlyList<string> workspacePaths);
}

/// <summary>
/// FileSystemWatcher on <c>&lt;repo&gt;/&lt;worktreeRoot&gt;</c> (folders, not recursive) and on each workspace's
/// <c>.sforge</c> folder, passing on only <c>req.md</c> (and <c>review-replies.md</c>, <c>review-stop.json</c> and
/// <c>review-stop-answers.json</c> as req), <c>verify.json</c> (and
/// <c>check-handoff.json</c>) and <c>sessions/*.json</c>.
/// </summary>
public sealed class RepositoryWatcher : IRepositoryWatcher
{
    /// <summary>The worktree folder sforge uses when <c>.sforge.json</c> does not name one.</summary>
    public const string DefaultWorktreeRoot = ".claude/worktrees";

    // The largest buffer Windows allows; a burst that still overflows raises Error, which asks for a full list.
    private const int BufferSize = 64 * 1024;

    private readonly object _lock = new();
    private List<FileSystemWatcher> _watchers = [];
    private bool _disposed;

    public event EventHandler? Changed;

    public void Watch(string repository, IReadOnlyList<string> workspacePaths)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(workspacePaths);

        var next = new List<FileSystemWatcher>();
        // While the worktree root does not exist, the 60 s refresh and window activation find a first workspace.
        TryAdd(next, Path.Combine(repository, WorktreeRoot(repository)), recursive: false, NotifyFilters.DirectoryName, OnRootEvent);
        foreach (var workspace in workspacePaths)
        {
            TryAdd(
                next,
                Path.Combine(repository, workspace, ".sforge"),
                recursive: true,
                NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                (_, e) => OnWorkspaceEvent(workspace, e));
        }

        List<FileSystemWatcher> old;
        lock (_lock)
        {
            if (_disposed)
            {
                old = next;
            }
            else
            {
                old = _watchers;
                _watchers = next;
            }
        }

        DisposeAll(old);
    }

    public void Dispose()
    {
        List<FileSystemWatcher> old;
        lock (_lock)
        {
            _disposed = true;
            old = _watchers;
            _watchers = [];
        }

        DisposeAll(old);
    }

    /// <summary>The file an event under a workspace's <c>.sforge</c> folder is about; null when it does not matter.</summary>
    private static WorkspaceFile? Classify(string? relativeName)
    {
        if (string.IsNullOrEmpty(relativeName))
        {
            return null;
        }

        var name = relativeName.Replace('/', Path.DirectorySeparatorChar);
        // The agent's review replies show on the detail page, and the lead's review stops and their answers on every page
        // that says what waits: a full details read refreshes them like the req (review-state-source, answers-watch).
        if (string.Equals(name, "req.md", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, ReviewPaths.RepliesFileName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, ReviewPaths.StopsFileName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, ReviewPaths.StopAnswersFileName, StringComparison.OrdinalIgnoreCase))
        {
            return WorkspaceFile.Req;
        }

        // The handoff: a read that began before the app wrote it would otherwise bring the old one back.
        if (string.Equals(name, "verify.json", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, CheckHandoffStore.FileName, StringComparison.OrdinalIgnoreCase))
        {
            return WorkspaceFile.Verify;
        }

        return string.Equals(Path.GetDirectoryName(name), "sessions", StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.GetExtension(name), ".json", StringComparison.OrdinalIgnoreCase)
            ? WorkspaceFile.Session
            : null;
    }

    // The worktreeRoot of .sforge.json; the default when the file is missing or unreadable.
    private static string WorktreeRoot(string repository)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(repository, ".sforge.json")));
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("worktreeRoot", out var root)
                && root.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(root.GetString())
                ? root.GetString()!
                : DefaultWorktreeRoot;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return DefaultWorktreeRoot;
        }
    }

    private static void DisposeAll(List<FileSystemWatcher> watchers)
    {
        foreach (var watcher in watchers)
        {
            watcher.Dispose();
        }
    }

    private void TryAdd(List<FileSystemWatcher> watchers, string folder, bool recursive, NotifyFilters filter, FileSystemEventHandler handler)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = recursive,
                NotifyFilter = filter,
                InternalBufferSize = BufferSize,
            };
            watcher.Created += handler;
            watcher.Changed += handler;
            watcher.Deleted += handler;
            watcher.Renamed += (sender, e) => handler(sender, e);
            watcher.Error += (_, _) => Raise(EventArgs.Empty);
            watcher.EnableRaisingEvents = true;
            watchers.Add(watcher);
            watcher = null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            // The folder went away between the check and the watch: the next list watches what is there then.
        }
        finally
        {
            watcher?.Dispose();
        }
    }

    private void OnRootEvent(object sender, FileSystemEventArgs e) => Raise(EventArgs.Empty);

    private void OnWorkspaceEvent(string workspacePath, FileSystemEventArgs e)
    {
        // A rename counts by either name: s.json.tmp -> s.json writes a state, s.json -> elsewhere removes one.
        if ((Classify(e.Name) ?? (e is RenamedEventArgs renamed ? Classify(renamed.OldName) : null)) is { } file)
        {
            Raise(new WorkspaceFileEventArgs(workspacePath, file));
        }
    }

    private void Raise(EventArgs e) => Changed?.Invoke(this, e);
}
