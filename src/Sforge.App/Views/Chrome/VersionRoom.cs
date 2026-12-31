namespace Sforge.App.Views.Chrome;

/// <summary>The widths, in DIPs, of the version and the repository name on the title bar; a version of 0 is hidden.</summary>
public readonly record struct VersionWidths(double Version, double RepositoryName);

/// <summary>Who gives way on the title bar when the window is narrow: the version, then the repository name, then the version goes.</summary>
public static class VersionRoom
{
    private const double LeastVersion = 64;
    private const double LeastRepositoryName = 40;

    /// <summary>
    /// Shares <paramref name="room"/> between the version, the gap before it, and the repository name (null without a
    /// repository button). A hidden version needs no gap.
    /// </summary>
    public static VersionWidths Share(double room, double version, double gap, double? repositoryName)
    {
        var name = repositoryName ?? 0;
        var leastVersion = Math.Min(LeastVersion, version);
        if (room - gap - leastVersion < Math.Min(LeastRepositoryName, name))
        {
            return new(0, Math.Clamp(room, 0, name));
        }

        var versionWidth = Math.Clamp(room - gap - name, leastVersion, version);
        return new(versionWidth, Math.Min(name, room - gap - versionWidth));
    }
}
