namespace Sforge.App.Core.Review;

/// <summary>How a line differs from the spec at the last submit (diff-view decision).</summary>
public enum ChangeKind
{
    Unchanged,
    Added,
    Changed,
    Removed,
}

/// <summary>How a piece of a word diff differs.</summary>
public enum DiffOp
{
    Same,
    Inserted,
    Deleted,
}

/// <summary>A piece of a word diff: a word with its trailing spaces, or one CJK character.</summary>
public sealed record DiffToken(string Text, DiffOp Op);

/// <summary>
/// One line of the compared spec. <see cref="Old"/> is null for an added line, <see cref="New"/> for a removed one.
/// <see cref="TextDiff"/> and <see cref="DetailDiff"/> are set for a changed line (empty otherwise).
/// </summary>
public sealed record LineChange(
    string Anchor,
    ChangeKind Kind,
    SpecLine? Old,
    SpecLine? New,
    IReadOnlyList<DiffToken> TextDiff,
    IReadOnlyList<DiffToken> DetailDiff);

/// <summary>Compares the spec lines at the last submit with the lines now, by anchor.</summary>
public static class SpecDiff
{
    /// <summary>
    /// The lines now in their order, each marked; a removed line follows the line that came before it in the old spec.
    /// </summary>
    public static IReadOnlyList<LineChange> Compare(IReadOnlyList<SpecLine> before, IReadOnlyList<SpecLine> after) =>
        throw new NotImplementedException();

    /// <summary>A word diff of two texts: Same + Inserted give <paramref name="after"/>, Same + Deleted give <paramref name="before"/>.</summary>
    public static IReadOnlyList<DiffToken> Words(string before, string after) => throw new NotImplementedException();
}
