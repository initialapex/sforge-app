namespace Sforge.App.Core.Checks;

/// <summary>The files an agent left for a case in <c>.sforge/evidence/&lt;case&gt;/</c>.</summary>
public interface ICheckEvidence
{
    /// <summary>The folder of the case, whether it exists or not.</summary>
    static string FolderOf(string worktree, string caseId) => Path.Combine(worktree, ".sforge", "evidence", caseId);

    /// <summary>The full paths, by name; empty when the folder is missing or cannot be read.</summary>
    IReadOnlyList<string> Files(string worktree, string caseId);

    /// <summary>The size in bytes; null when it is not known.</summary>
    long? SizeOf(string path) => null;
}

/// <inheritdoc />
public sealed class CheckEvidence : ICheckEvidence
{
    public IReadOnlyList<string> Files(string worktree, string caseId)
    {
        ArgumentException.ThrowIfNullOrEmpty(worktree);
        ArgumentException.ThrowIfNullOrEmpty(caseId);
        try
        {
            return [.. Directory.GetFiles(ICheckEvidence.FolderOf(worktree, caseId)).Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    public long? SizeOf(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        try
        {
            return new FileInfo(path).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
