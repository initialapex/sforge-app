using System.Globalization;
using System.Text.RegularExpressions;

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
public static partial class CloneProgressParser
{
    /// <summary>The progress a line tells, or null for a line that tells none.</summary>
    public static CloneProgress? Parse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.StartsWith("Cloning into", StringComparison.Ordinal) || line.StartsWith("remote:", StringComparison.Ordinal))
        {
            return new CloneProgress(ClonePhase.Connecting, 0, 0, 0);
        }

        if (Counter().Match(line) is not { Success: true } match)
        {
            return null;
        }

        ClonePhase? phase = match.Groups["label"].Value switch
        {
            "Receiving objects" or "Unpacking objects" => ClonePhase.Receiving,
            "Resolving deltas" or "Updating files" or "Checking out files" => ClonePhase.CheckingOut,
            _ => null,
        };
        return phase is { } known
            ? new CloneProgress(known, Number<int>(match, "percent"), Number<long>(match, "done"), Number<long>(match, "total"))
            : null;
    }

    private static T Number<T>(Match match, string group)
        where T : IParsable<T> => T.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    // "Receiving objects:  45% (134/297)", also in its final form with the size and "done.".
    [GeneratedRegex(@"^(?<label>[A-Za-z ]+):\s+(?<percent>\d{1,3})% \((?<done>\d+)/(?<total>\d+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex Counter();
}
