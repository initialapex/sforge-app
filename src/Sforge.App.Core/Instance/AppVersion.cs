using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Sforge.App.Core.Instance;

/// <summary>The versions that tools/Update-GitVersion.ps1 writes: 0.6.0, 0.7.0-beta.2, and 0.6.0-5-g1a2b3c4 five commits after a tag.</summary>
public static partial class AppVersion
{
    /// <summary>The version that the build wrote into <paramref name="assembly"/>.</summary>
    public static string Of(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
    }

    /// <summary>
    /// Below, at, or above 0 when <paramref name="a"/> is older than, as new as, or newer than <paramref name="b"/>. Text that
    /// is no version is older than every version.
    /// </summary>
    public static int Compare(string? a, string? b)
    {
        var (left, right) = (KeyOf(a), KeyOf(b));
        for (var i = 0; i < left.Length; i++)
        {
            if (left[i].CompareTo(right[i]) is not 0 and var order)
            {
                return order;
            }
        }

        return 0;
    }

    // Major, minor, patch, the stage (alpha, beta, rc, release), its number, and the commits since the tag.
    private static long[] KeyOf(string? version)
    {
        var match = Pattern().Match(version ?? string.Empty);
        if (!match.Success)
        {
            return [-1, 0, 0, 0, 0, 0];
        }

        var stage = match.Groups["stage"].Value switch
        {
            "alpha" => 0,
            "beta" => 1,
            "rc" => 2,
            _ => 3,
        };
        return [Number("major"), Number("minor"), Number("patch"), stage, Number("n"), Number("commits")];

        long Number(string group) => long.TryParse(match.Groups[group].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    [GeneratedRegex(@"^v?(?<major>\d+)\.(?<minor>\d+)(\.(?<patch>\d+))?(-(?<stage>alpha|beta|rc)\.?(?<n>\d+)?)?(-(?<commits>\d+)-g[0-9a-f]+)?", RegexOptions.ExplicitCapture)]
    private static partial Regex Pattern();
}
