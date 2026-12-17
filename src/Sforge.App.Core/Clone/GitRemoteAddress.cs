using System.Globalization;
using System.Text.RegularExpressions;

namespace Sforge.App.Core.Clone;

/// <summary>How a remote is reached: SSH (scp-like or <c>ssh://</c>) or HTTP(S).</summary>
public enum RemoteKind
{
    Ssh,
    Https,
}

/// <summary>
/// A git remote address the clone page accepts (form-rules decision): <c>user@host:path</c>,
/// <c>ssh://[user@]host[:port]/path</c> and <c>http(s)://host[:port]/path</c>. <see cref="Path"/> has no trailing
/// <c>.git</c> or <c>/</c>; <see cref="User"/> is <c>git</c> for an <c>ssh://</c> address without a user and null for
/// HTTPS; <see cref="Port"/> is null when the address names none.
/// </summary>
public sealed partial record GitRemoteAddress(RemoteKind Kind, string? User, string Host, int? Port, string Path, string Url)
{
    /// <summary>The repository's name: the last segment of <see cref="Path"/>.</summary>
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];

    /// <summary>"<c>host/path</c>", as the check page shows the origin.</summary>
    public string Display => Host + "/" + Path;

    /// <summary>Parses an address as typed; null when it is not one of the accepted forms.</summary>
    public static GitRemoteAddress? TryParse(string? text)
    {
        var url = text?.Trim();
        if (string.IsNullOrEmpty(url))
        {
            return null;
        }

        if (ScpLike().Match(url) is { Success: true } scp)
        {
            return new GitRemoteAddress(RemoteKind.Ssh, scp.Groups["user"].Value, scp.Groups["host"].Value, null, scp.Groups["path"].Value, url);
        }

        if (SshUrl().Match(url) is { Success: true } ssh)
        {
            var user = ssh.Groups["user"].Success ? ssh.Groups["user"].Value : "git";
            return new GitRemoteAddress(RemoteKind.Ssh, user, ssh.Groups["host"].Value, PortOf(ssh), ssh.Groups["path"].Value, url);
        }

        if (HttpUrl().Match(url) is { Success: true } http)
        {
            return new GitRemoteAddress(RemoteKind.Https, null, http.Groups["host"].Value, PortOf(http), http.Groups["path"].Value, url);
        }

        return null;
    }

    /// <summary>The HTTPS address of the same repository: <c>https://host/path.git</c> (an SSH port is dropped).</summary>
    public string ToHttpsUrl()
    {
        var port = Kind == RemoteKind.Https && Port is { } p ? ":" + p.ToString(CultureInfo.InvariantCulture) : string.Empty;
        return $"https://{Host}{port}/{Path}.git";
    }

    private static int? PortOf(Match match) =>
        match.Groups["port"].Success && int.TryParse(match.Groups["port"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            ? port
            : null;

    // user@host:path, where the path does not start with a slash (that would be a local path on some systems).
    [GeneratedRegex(@"^(?<user>[\w.-]+)@(?<host>[\w.-]+):(?!/)(?<path>.+?)(\.git)?/?$", RegexOptions.CultureInvariant)]
    private static partial Regex ScpLike();

    [GeneratedRegex(@"^ssh://(?:(?<user>[\w.-]+)@)?(?<host>[\w.-]+)(?::(?<port>\d+))?/(?<path>.+?)(\.git)?/?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex SshUrl();

    [GeneratedRegex(@"^https?://(?<host>[\w.-]+)(?::(?<port>\d+))?/(?<path>.+?)(\.git)?/?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex HttpUrl();
}
