using System.Text.Json;

namespace Sforge.App.Core.Checks;

/// <summary>The command that opens the program to check: <c>runCommand</c> of <c>.sforge.json</c> (setting-name decision).</summary>
public static class RunCommand
{
    /// <summary>
    /// The command of <paramref name="worktree"/>'s own file, else that of the main checkout <paramref name="repository"/>; null
    /// when neither has one that is not blank, or cannot be read. Never throws for a file.
    /// </summary>
    public static string? Read(string worktree, string? repository) =>
        In(worktree) ?? (repository is null ? null : In(repository));

    private static string? In(string folder)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, ".sforge.json")));
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("runCommand", out var command)
                && command.ValueKind == JsonValueKind.String
                && command.GetString()?.Trim() is { Length: > 0 } text
                    ? text
                    : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }
}
