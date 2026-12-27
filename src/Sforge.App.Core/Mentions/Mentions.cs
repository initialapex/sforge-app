using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Mentions;

/// <summary>A repository whose files can be marked: the folder on disk that is searched (mention-search-folders).</summary>
public sealed record MentionRepository(string Name, string Folder);

/// <summary>A file or folder of a repository; <see cref="Path"/> is relative, with <c>/</c>, and ends with one for a folder.</summary>
public sealed record MentionEntry(MentionRepository Repository, string Path, DateTimeOffset? ChangedAt = null)
{
    public bool IsFolder => Path.EndsWith('/');
}

/// <summary>Lists what can be marked in a repository.</summary>
public interface IMentionFiles
{
    /// <summary>The files as they are on disk now, without the ignored ones, and their folders; null when the repository cannot be read.</summary>
    Task<IReadOnlyList<MentionEntry>?> ListAsync(MentionRepository repository, CancellationToken cancellationToken = default);
}

/// <summary>Asks git: tracked files, and new ones that are not ignored.</summary>
public sealed class GitMentionFiles : IMentionFiles
{
    public GitMentionFiles(IProcessRunner runner) => Runner = runner;

    private IProcessRunner Runner { get; }

    public Task<IReadOnlyList<MentionEntry>?> ListAsync(MentionRepository repository, CancellationToken cancellationToken = default) =>
        Runner is null ? throw new ArgumentNullException(nameof(repository)) : throw new NotImplementedException();
}

/// <summary>Finds entries by what was typed after the @ (mention-design).</summary>
public static class MentionSearch
{
    public const int Limit = 50;

    /// <param name="query">What follows the @; <c>name:</c> in front searches that repository only. Empty: the current repository's files that changed last.</param>
    /// <param name="current">The repository that goes first among equal matches.</param>
    public static IReadOnlyList<MentionEntry> Find(IReadOnlyList<MentionEntry> entries, string query, MentionRepository current) => throw new NotImplementedException();
}

/// <summary>How a marked file is written: short in the box and in the conversation, as a path claude reads in the message (mention-format).</summary>
public static class MentionText
{
    /// <summary><c>@src/a.cs</c>, with <paramref name="withRepository"/> <c>@sforge:src/a.cs</c>, and in quotation marks when claude needs them.</summary>
    public static string Write(MentionEntry entry, bool withRepository) => throw new NotImplementedException();

    /// <summary>
    /// Writes each picked mention as <c>@"path"</c>: relative in the folder the agent works in, else the full path. A
    /// mention that was typed by hand stays as it is.
    /// </summary>
    public static string ToMessage(string text, IReadOnlyCollection<MentionEntry> picked, string agentFolder) => throw new NotImplementedException();

    /// <summary>The message with the short form of each mention of these repositories, the agent's own first.</summary>
    public static string ToShown(string message, IReadOnlyList<MentionRepository> repositories) => throw new NotImplementedException();
}
