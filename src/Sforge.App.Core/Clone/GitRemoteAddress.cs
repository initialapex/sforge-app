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
public sealed record GitRemoteAddress(RemoteKind Kind, string? User, string Host, int? Port, string Path, string Url)
{
    /// <summary>The repository's name: the last segment of <see cref="Path"/>.</summary>
    public string Name => throw new NotImplementedException();

    /// <summary>"<c>host/path</c>", as the check page shows the origin.</summary>
    public string Display => throw new NotImplementedException();

    /// <summary>Parses an address as typed; null when it is not one of the accepted forms.</summary>
    public static GitRemoteAddress? TryParse(string? text) => throw new NotImplementedException();

    /// <summary>The HTTPS address of the same repository: <c>https://host/path.git</c> (an SSH port is dropped).</summary>
    public string ToHttpsUrl() => throw new NotImplementedException();
}
