namespace Sforge.App.Core.Checks;

/// <summary>The files an agent left for a case in <c>.sforge/evidence/&lt;case&gt;/</c>.</summary>
public interface ICheckEvidence
{
    /// <summary>The full paths, by name; empty when the folder is missing or cannot be read.</summary>
    IReadOnlyList<string> Files(string worktree, string caseId);
}

/// <inheritdoc />
public sealed class CheckEvidence : ICheckEvidence
{
    public IReadOnlyList<string> Files(string worktree, string caseId) => throw new NotImplementedException();
}
