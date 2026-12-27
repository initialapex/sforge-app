using System.Collections.Concurrent;
using System.Text.Json;
using Sforge.App.Core.Hub;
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
    private static readonly TimeSpan GitTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PluginListTimeout = TimeSpan.FromSeconds(60);

    // What was found last for each folder; null when nothing was.
    private readonly ConcurrentDictionary<string, string?> _found = new(RepositoryPaths.Comparer);

    /// <summary>The exe that the last search for the folder found, when it still exists; null before the first one.</summary>
    public string? Known(string folder) => Existing(_found.GetValueOrDefault(folder));

    public async Task<ExeLocation> LocateAsync(string? option, string? folder, CancellationToken cancellationToken = default)
    {
        var location = await SearchAsync(option, folder, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            _found[folder] = location.Path;
        }

        return location;
    }

    private async Task<ExeLocation> SearchAsync(string? option, string? folder, CancellationToken cancellationToken)
    {
        var looked = new List<string>();
        if (!string.IsNullOrWhiteSpace(option))
        {
            var path = Existing(option);
            looked.Add($"--sforge {option}");
            if (path is not null)
            {
                return new ExeLocation(path, looked);
            }
        }

        if (!string.IsNullOrWhiteSpace(folder))
        {
            var recorded = await ConfigValueAsync(folder, cancellationToken).ConfigureAwait(false);
            looked.Add(recorded is null ? $"git config sforge.exe ({folder})" : $"git config sforge.exe ({folder}): {recorded}");
            var path = Existing(recorded);
            if (path is not null)
            {
                return new ExeLocation(path, looked);
            }
        }

        var pinned = await PluginExeAsync(cancellationToken).ConfigureAwait(false);
        looked.Add(pinned is null ? "sforge plugin (claude plugin list)" : $"sforge plugin: {pinned}");
        return new ExeLocation(Existing(pinned), looked);
    }

    private async Task<string?> ConfigValueAsync(string folder, CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(
            new ProcessRequest("git", ["-C", folder, "config", "--get", "sforge.exe"], null, GitTimeout), cancellationToken).ConfigureAwait(false);
        if (!result.Started || result.TimedOut || result.ExitCode != 0)
        {
            return null;
        }

        var value = result.StdOut.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        return value;
    }

    private async Task<string?> PluginExeAsync(CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(
            new ProcessRequest("claude", ["plugin", "list", "--json"], null, PluginListTimeout), cancellationToken).ConfigureAwait(false);
        if (!result.Started || result.TimedOut || result.ExitCode != 0)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(result.StdOut);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var plugin in document.RootElement.EnumerateArray())
            {
                if (plugin.ValueKind == JsonValueKind.Object
                    && Text(plugin, "id")?.StartsWith("sforge@", StringComparison.Ordinal) == true
                    && plugin.TryGetProperty("enabled", out var enabled) && enabled.ValueKind == JsonValueKind.True
                    && Text(plugin, "installPath") is { Length: > 0 } installPath)
                {
                    return Path.Combine(installPath, "tools", "sforge.exe");
                }
            }
        }
        catch (JsonException)
        {
            // Not the list the app knows: the plugin's CLI counts as not found.
        }

        return null;
    }

    private string? Existing(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            var full = Path.GetFullPath(path);
            return fileExists(full) ? full : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
        catch (PathTooLongException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
