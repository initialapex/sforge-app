using System.IO;

namespace Sforge.App.ViewModels;

/// <summary>The names the screens show for repository folders.</summary>
internal static class RepositoryNames
{
    /// <summary>The folder's own name; the whole path for a drive's root.</summary>
    public static string Of(string folder) =>
        Path.GetFileName(Trim(folder)) is { Length: > 0 } name ? name : folder;

    /// <summary>
    /// One name per folder of a group, in the same order: the folder's name, with its parent folder in front when another
    /// one has the same name, and the whole path when that is still not enough. The lists and the AutomationIds tell the
    /// repositories apart by it.
    /// </summary>
    public static IReadOnlyList<string> Keys(IReadOnlyList<string> folders)
    {
        var names = folders.Select(Of).ToList();
        var longer = folders.Select((folder, i) => IsUnique(names, i) ? names[i] : WithParent(folder)).ToList();
        return [.. folders.Select((folder, i) => IsUnique(longer, i) ? longer[i] : folder)];
    }

    private static bool IsUnique(List<string> names, int index) =>
        names.Count(n => string.Equals(n, names[index], StringComparison.OrdinalIgnoreCase)) == 1;

    private static string WithParent(string folder) =>
        Path.GetDirectoryName(Trim(folder)) is { Length: > 0 } parent && Path.GetFileName(parent) is { Length: > 0 } name
            ? name + "/" + Of(folder)
            : folder;

    private static string Trim(string folder) => folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
