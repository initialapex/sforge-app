using System.Text.Json;

namespace Sforge.App.Core.Hub;

/// <summary>The remote and the base branch that a repository's <c>.sforge.json</c> names.</summary>
internal sealed record RepositoryConfig(string Remote, string BaseBranch)
{
    private const string DefaultRemote = "origin";
    private const string DefaultBase = "develop";

    /// <summary>The defaults when the file or a value is missing or unreadable.</summary>
    public static async Task<RepositoryConfig> ReadAsync(string repository, CancellationToken cancellationToken)
    {
        try
        {
            var text = await File.ReadAllTextAsync(Path.Combine(repository, ".sforge.json"), cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(text);
            return new(Value(document.RootElement, "remote") ?? DefaultRemote, Value(document.RootElement, "baseBranch") ?? DefaultBase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(DefaultRemote, DefaultBase);
        }

        static string? Value(JsonElement root, string name) =>
            root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(value.GetString())
                ? value.GetString()
                : null;
    }
}
