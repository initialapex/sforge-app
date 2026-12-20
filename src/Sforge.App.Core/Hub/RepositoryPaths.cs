using System.Diagnostics.CodeAnalysis;

namespace Sforge.App.Core.Hub;

/// <summary>Compares paths of repositories, which come from the developer, the CLI and the app's files.</summary>
public static class RepositoryPaths
{
    /// <summary>One path with and without a separator at its end, in any case, is one repository.</summary>
    public static IEqualityComparer<string> Comparer { get; } = new PathComparer();

    public static bool Same(string? a, string? b) => a is null ? b is null : b is not null && Comparer.Equals(a, b);

    /// <summary>True when <paramref name="path"/> is <paramref name="folder"/> or in it; a folder whose name only starts alike is not.</summary>
    public static bool Contains(string folder, string path) =>
        FullPathOf(folder) is { } outer
        && FullPathOf(path) is { } inner
        && (inner + "/").StartsWith(outer.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>The full path with forward slashes and no separator at its end; null for text that is no path.</summary>
    internal static string? FullPathOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Replace('\\', '/'))).Replace('\\', '/');
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // A path that is no path names no workspace.
            return null;
        }
    }

    private sealed class PathComparer : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) =>
            Path.TrimEndingDirectorySeparator(x.AsSpan()).Equals(Path.TrimEndingDirectorySeparator(y.AsSpan()), StringComparison.OrdinalIgnoreCase);

        public int GetHashCode([DisallowNull] string obj) =>
            string.GetHashCode(Path.TrimEndingDirectorySeparator(obj.AsSpan()), StringComparison.OrdinalIgnoreCase);
    }
}
