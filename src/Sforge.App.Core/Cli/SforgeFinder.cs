using Sforge.App.Core.Localization;

namespace Sforge.App.Core.Cli;

/// <summary>No sforge.exe was found, so no agent may start: its guard could not run. The message is for the developer.</summary>
public sealed class SforgeNotFoundException(string message) : InvalidOperationException(message);

/// <summary>Gives the sforge.exe whose guard a claude about to start runs (guard-find-or-refuse decision).</summary>
public interface ISforgeFinder
{
    /// <summary>
    /// <paramref name="known"/> when that file still exists, otherwise the one found again for <paramref name="folder"/>.
    /// </summary>
    /// <exception cref="SforgeNotFoundException">There is none.</exception>
    Task<string> FindAsync(string known, string folder, CancellationToken cancellationToken = default);
}

/// <summary>Finds it again in the order of the environment check (<see cref="SforgeExeLocator"/>).</summary>
public sealed class SforgeFinder(string? sforgeOption, SforgeExeLocator locator, Func<string, bool> fileExists, Localizer localizer) : ISforgeFinder
{
    public async Task<string> FindAsync(string known, string folder, CancellationToken cancellationToken = default)
    {
        if (known.Length > 0 && fileExists(known))
        {
            return known;
        }

        var found = await locator.LocateAsync(sforgeOption, folder, cancellationToken).ConfigureAwait(false);
        return found.Path ?? throw new SforgeNotFoundException(localizer.Get("chat.sforgeNotFound"));
    }
}
