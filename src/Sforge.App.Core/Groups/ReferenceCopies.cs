using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Groups;

/// <summary>
/// The app's own copy of a repository for agents to read (reference-copy decision): <see cref="Path"/> is checked out
/// at <see cref="Commit"/> of <see cref="Ref"/>; <see cref="Source"/> is the developer's checkout, which stays untouched.
/// </summary>
public sealed record ReferenceCopy(string Name, string Source, string Path, string Ref, string Commit);

/// <summary>Makes and refreshes the copies.</summary>
public interface IReferenceCopies
{
    /// <summary>
    /// The copy of <paramref name="source"/> at the newest base branch; null when there is none and none could be made.
    /// A refresh that fails gives the copy as it is.
    /// </summary>
    Task<ReferenceCopy?> PrepareAsync(string source, CancellationToken cancellationToken = default);

    /// <summary>Deletes the copies of repositories that are not in <paramref name="sources"/>.</summary>
    void Prune(IEnumerable<string> sources);
}

/// <summary>
/// Keeps the copies in <c>&lt;data-dir&gt;\references\&lt;name&gt;-&lt;hash&gt;</c>. A copy is a clone of the developer's checkout,
/// which git only reads: it has the remote <c>checkout</c> (that checkout, for its local branches) and the remote
/// <c>origin</c> (the checkout's own remote, for the newest base branch), and it can push to neither.
/// </summary>
public sealed class ReferenceCopies(string dataRoot, IProcessRunner runner, TimeProvider time) : IReferenceCopies
{
    /// <summary>The remote name under which a copy holds the developer's local branches.</summary>
    public const string CheckoutRemote = "checkout";

    /// <summary>How long a fetched base branch counts as the newest.</summary>
    public static readonly TimeSpan Freshness = TimeSpan.FromMinutes(2);

    /// <summary>How long a repository of which no copy could be made is not tried again: a clone of a large one takes minutes.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);

    private const string OriginRemote = "origin";
    private const string NewSuffix = ".new";
    private const string OldSuffix = ".old";

    // Another run of the app on the same data folder may be making or replacing a copy: only what no run can still be
    // busy with is a leftover.
    private static readonly TimeSpan LeftoverAge = TimeSpan.FromDays(1);

    // Only the network is waited for that briefly: without it the version known here is good enough.
    private static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(20);

    // A large repository takes its time on the first clone; the limit only stops a hung git.
    private static readonly TimeSpan LocalTimeout = TimeSpan.FromMinutes(10);

    // No question on a terminal or in a window that nobody sees, and no download of large files nobody asked for.
    private static readonly IReadOnlyDictionary<string, string> Environment = new Dictionary<string, string>
    {
        ["GIT_TERMINAL_PROMPT"] = "0",
        ["GCM_INTERACTIVE"] = "never",
        ["GIT_LFS_SKIP_SMUDGE"] = "1",
    };

    // An app started from a git hook or alias has these: they would lead git to that repository instead of the copy.
    private static readonly IReadOnlyList<string> NotInherited =
    [
        "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_OBJECT_DIRECTORY",
        "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_PREFIX", "GIT_NAMESPACE", "GIT_SHALLOW_FILE",
    ];

    // One preparation at a time per copy.
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.OrdinalIgnoreCase);

    // When the copy last asked the remote, answered or not: an unreachable one is not waited for at every start.
    private readonly ConcurrentDictionary<string, long> _fetched = new(StringComparer.OrdinalIgnoreCase);

    // When making the copy last failed.
    private readonly ConcurrentDictionary<string, long> _failed = new(StringComparer.OrdinalIgnoreCase);

    public string Folder => Path.Combine(dataRoot, "references");

    public async Task<ReferenceCopy?> PrepareAsync(string source, CancellationToken cancellationToken = default)
    {
        if (PathOf(source) is not { } path)
        {
            return null;
        }

        var gate = LockOf(path);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return (Directory.Exists(path) ? await RefreshAsync(source, path, path, cancellationToken).ConfigureAwait(false) : null)
                ?? await MakeAsync(source, path, cancellationToken).ConfigureAwait(false)
                ?? await AsItIsAsync(source, path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            gate.Release();
        }
    }

    // Also what a run that was killed left behind, once it is old. A copy in use now is of a repository that is open: it
    // stays.
    public void Prune(IEnumerable<string> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        if (!Directory.Exists(Folder))
        {
            return;
        }

        var keep = sources.Select(PathOf).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in Directory.GetDirectories(Folder).Where(f => !keep.Contains(f)))
        {
            if (folder.EndsWith(NewSuffix, StringComparison.Ordinal) || folder.EndsWith(OldSuffix, StringComparison.Ordinal))
            {
                if (time.GetUtcNow().UtcDateTime - Directory.GetLastWriteTimeUtc(folder) > LeftoverAge)
                {
                    TryDelete(folder);
                }

                continue;
            }

            var gate = LockOf(folder);
            if (!gate.Wait(0))
            {
                continue;
            }

            try
            {
                MoveAside(folder);
                Delete(folder + OldSuffix);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // An agent still reads it: the next start of the app tries again.
            }
            finally
            {
                gate.Release();
            }
        }
    }

    private SemaphoreSlim LockOf(string path) => _locks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));

    // The name is for the reader, the hash tells two repositories of the same name apart. The path becomes a permission
    // pattern of claude (reference-rules), so it has no character that means something there.
    private string? PathOf(string source)
    {
        if (RepositoryPaths.FullPathOf(source) is not { } full)
        {
            return null;
        }

        var name = string.Concat(Path.GetFileName(full).Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '-'));
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(full.ToLowerInvariant())));
        return Path.Combine(Folder, $"{name}-{hash[..8]}");
    }

    private static string NameOf(string source) => Path.GetFileName(Path.TrimEndingDirectorySeparator(source));

    // Brings the copy in <folder> up to date and undoes what was changed in it; null when git cannot. <path> is where the
    // copy is in the end, also while it is made beside it.
    private async Task<ReferenceCopy?> RefreshAsync(string source, string folder, string path, CancellationToken cancellationToken)
    {
        var config = await RepositoryConfig.ReadAsync(source, cancellationToken).ConfigureAwait(false);
        var origin = await OriginOfAsync(source, config.Remote, cancellationToken).ConfigureAwait(false);
        if (!await ConnectAsync(folder, CheckoutRemote, source, cancellationToken).ConfigureAwait(false)
            || await GitAsync(folder, LocalTimeout, cancellationToken, "fetch", "--prune", CheckoutRemote).ConfigureAwait(false) is null)
        {
            return null;
        }

        if (origin is not null)
        {
            if (!await ConnectAsync(folder, OriginRemote, origin, cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            // What the checkout knows of the remote, for the time without a network. It may be older than what the copy
            // fetched itself, so nothing is forced, and refs that stay behind make git fail without harm.
            await GitAsync(
                folder, LocalTimeout, cancellationToken,
                "fetch", CheckoutRemote, $"refs/remotes/{config.Remote}/*:refs/remotes/{OriginRemote}/*", $"^refs/remotes/{config.Remote}/HEAD").ConfigureAwait(false);
            if (!_fetched.TryGetValue(path, out var last) || time.GetElapsedTime(last) > Freshness)
            {
                await GitAsync(folder, FetchTimeout, cancellationToken, "fetch", "--prune", OriginRemote).ConfigureAwait(false);
                _fetched[path] = time.GetTimestamp();
            }
        }

        if (await FindAsync(source, folder, config.BaseBranch, origin is not null, cancellationToken).ConfigureAwait(false) is not var (name, commit)
            || await GitAsync(folder, LocalTimeout, cancellationToken, "checkout", "--force", "--detach", commit).ConfigureAwait(false) is null
            || await GitAsync(folder, LocalTimeout, cancellationToken, "clean", "-ffdx").ConfigureAwait(false) is null)
        {
            return null;
        }

        return new ReferenceCopy(NameOf(source), source, path, name, commit);
    }

    // Made beside its place and only then put there, so a clone that fails leaves the copy that was there.
    private async Task<ReferenceCopy?> MakeAsync(string source, string path, CancellationToken cancellationToken)
    {
        if (_failed.TryGetValue(path, out var last) && time.GetElapsedTime(last) < RetryAfter)
        {
            return null;
        }

        var copy = await CloneAsync(source, path, cancellationToken).ConfigureAwait(false);
        if (copy is null)
        {
            _failed[path] = time.GetTimestamp();
        }
        else
        {
            _failed.TryRemove(path, out _);
        }

        return copy;
    }

    private async Task<ReferenceCopy?> CloneAsync(string source, string path, CancellationToken cancellationToken)
    {
        // The process in the name: two runs of the app may make the same copy at once.
        var made = $"{path}.{System.Environment.ProcessId}{NewSuffix}";
        try
        {
            Directory.CreateDirectory(Folder);
            Delete(made);

            // No hard links: a changed or deleted object file of the copy would be the developer's object file.
            if (await RunAsync(Folder, LocalTimeout, cancellationToken, "clone", "--no-checkout", "--no-hardlinks", "--origin", CheckoutRemote, source, made).ConfigureAwait(false) is null)
            {
                return null;
            }

            _fetched.TryRemove(path, out _);
            if (await RefreshAsync(source, made, path, cancellationToken).ConfigureAwait(false) is not { } copy)
            {
                return null;
            }

            if (Directory.Exists(path))
            {
                MoveAside(path);
            }

            Directory.Move(made, path);
            TryDelete(path + OldSuffix);
            return copy;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An agent holds the copy that is there, or the disk is full.
            return null;
        }
        finally
        {
            TryDelete(made);
        }
    }

    // The copy of an earlier start, when neither a refresh nor a new one works.
    private async Task<ReferenceCopy?> AsItIsAsync(string source, string path, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(path) || await CommitAsync(path, "HEAD", cancellationToken).ConfigureAwait(false) is not { } commit)
        {
            return null;
        }

        var config = await RepositoryConfig.ReadAsync(source, cancellationToken).ConfigureAwait(false);
        var found = await FindAsync(source, path, config.BaseBranch, withOrigin: true, cancellationToken).ConfigureAwait(false);
        return new ReferenceCopy(NameOf(source), source, path, found?.Ref ?? "HEAD", commit);
    }

    // The newest base branch, else the developer's own, else the branch the developer is on, else (on none) the commit.
    private async Task<(string Ref, string Commit)?> FindAsync(
        string source, string folder, string baseBranch, bool withOrigin, CancellationToken cancellationToken)
    {
        foreach (var name in (string[])[.. withOrigin ? [$"{OriginRemote}/{baseBranch}"] : Array.Empty<string>(), $"{CheckoutRemote}/{baseBranch}"])
        {
            if (await CommitAsync(folder, "refs/remotes/" + name, cancellationToken).ConfigureAwait(false) is { } commit)
            {
                return (name, commit);
            }
        }

        if (await RunAsync(source, LocalTimeout, cancellationToken, "symbolic-ref", "--quiet", "--short", "HEAD").ConfigureAwait(false) is { Length: > 0 } branch)
        {
            return await CommitAsync(folder, $"refs/remotes/{CheckoutRemote}/{branch}", cancellationToken).ConfigureAwait(false) is { } current
                ? ($"{CheckoutRemote}/{branch}", current)
                : null;
        }

        // No branch leads to it, so the fetch of the branches did not bring it.
        return await GitAsync(folder, LocalTimeout, cancellationToken, "fetch", CheckoutRemote, "HEAD").ConfigureAwait(false) is not null
            && await CommitAsync(folder, "FETCH_HEAD", cancellationToken).ConfigureAwait(false) is { } detached
                ? (CheckoutRemote + " HEAD", detached)
                : null;
    }

    private async Task<string?> CommitAsync(string folder, string name, CancellationToken cancellationToken) =>
        await GitAsync(folder, LocalTimeout, cancellationToken, "rev-parse", "--verify", "--quiet", "--short", name + "^{commit}").ConfigureAwait(false) is { Length: > 0 } commit
            ? commit
            : null;

    // The address of the checkout's remote; null when it has none. A relative one is relative to the checkout.
    private async Task<string?> OriginOfAsync(string source, string remote, CancellationToken cancellationToken) =>
        await RunAsync(source, LocalTimeout, cancellationToken, "remote", "get-url", remote).ConfigureAwait(false) is { Length: > 0 } url
            ? url.StartsWith('.') ? Path.GetFullPath(Path.Combine(source, url)) : url
            : null;

    // Every time, because whoever changed the copy may have changed these too. The address to push to is a folder that
    // does not exist: git fails on it at once, while a made-up host name would be looked up first. Its name is what the
    // agent reads in git's message.
    private async Task<bool> ConnectAsync(string folder, string remote, string url, CancellationToken cancellationToken)
    {
        (string Key, string Value)[] values =
        [
            ("url", url),
            ("fetch", $"+refs/heads/*:refs/remotes/{remote}/*"),
            ("pushurl", Path.Combine(Folder, "no-push-from-a-read-only-copy")),
        ];
        foreach (var (key, value) in values)
        {
            if (await GitAsync(folder, LocalTimeout, cancellationToken, "config", "--replace-all", $"remote.{remote}.{key}", value).ConfigureAwait(false) is null)
            {
                return false;
            }
        }

        return true;
    }

    // Git of the copy itself: the folder is named, because in a copy whose .git is broken git would go on to look in the
    // folders above and change the repository it finds there.
    private Task<string?> GitAsync(string folder, TimeSpan timeout, CancellationToken cancellationToken, params string[] arguments) =>
        RunAsync(folder, timeout, cancellationToken, ["--git-dir=" + Path.Combine(folder, ".git"), "--work-tree=" + folder, .. arguments]);

    // What git wrote, or null when it failed. No hooks: the developer's are for the developer's own commands.
    private async Task<string?> RunAsync(string folder, TimeSpan timeout, CancellationToken cancellationToken, params string[] arguments)
    {
        var request = new ProcessRequest(
            "git", ["-c", "core.longpaths=true", "-c", "core.hooksPath=/dev/null", .. arguments], folder, timeout, Environment)
        {
            WithoutEnvironment = NotInherited,
        };
        var result = await runner.RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result is { Started: true, TimedOut: false, ExitCode: 0 } ? result.StdOut.Trim() : null;
    }

    // In one step, so a copy that is in use stays whole instead of losing some of its files.
    private static void MoveAside(string path)
    {
        Delete(path + OldSuffix);
        Directory.Move(path, path + OldSuffix);
    }

    private static void TryDelete(string folder)
    {
        try
        {
            Delete(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The next preparation, or a start of the app when it is old, deletes it.
        }
    }

    // git writes its objects read-only. A link in the copy is deleted, never what it leads to.
    private static void Delete(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        var files = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", files).Where(f => f.IsReadOnly))
        {
            file.IsReadOnly = false;
        }

        Directory.Delete(folder, recursive: true);
    }
}
