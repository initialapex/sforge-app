// Target stubs: the parameters are read once the members are implemented; remove this line then.
#pragma warning disable CS9113
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Cli;

/// <summary>Where the sforge.exe was found (null when nowhere), and the places looked at, in order.</summary>
public sealed record ExeLocation(string? Path, IReadOnlyList<string> Looked);

/// <summary>
/// Finds the sforge.exe the app runs (sforge-exe decision): the <c>--sforge</c> option, then the repository's
/// config value <c>sforge.exe</c>, then the CLI the sforge plugin pins (<c>&lt;installPath&gt;\tools\sforge.exe</c> of
/// the enabled <c>sforge@...</c> entry of <c>claude plugin list --json</c>). Only files that exist count.
/// </summary>
public sealed class SforgeExeLocator(IProcessRunner runner, Func<string, bool> fileExists)
{
    public Task<ExeLocation> LocateAsync(string? option, string? folder, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
