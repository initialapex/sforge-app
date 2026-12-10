namespace Sforge.App.Core.Clone;

/// <summary>Where a clone is: before any object arrives, downloading objects, or after the download.</summary>
public enum ClonePhase
{
    Connecting,
    Receiving,
    CheckingOut,
}

/// <summary>One progress report of a clone; <see cref="Done"/> and <see cref="Total"/> count objects while receiving.</summary>
public sealed record CloneProgress(ClonePhase Phase, int Percent, long Done, long Total);

/// <summary>Reads git's <c>--progress</c> lines (stderr split at <c>\r</c> and <c>\n</c>).</summary>
public static class CloneProgressParser
{
    /// <summary>The progress a line tells, or null for a line that tells none.</summary>
    public static CloneProgress? Parse(string line) => throw new NotImplementedException();
}
