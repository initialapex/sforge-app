using System.Text.Json;
using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Clone;

/// <summary>The parent folder of the last successful clone, kept in <c>&lt;data-dir&gt;\clone.json</c> (default-parent decision).</summary>
public sealed class CloneSettings(string dataRoot, IFileSystem files)
{
    private const string LastParentKey = "lastParent";

    public string FilePath => Path.Combine(dataRoot, "clone.json");

    /// <summary>The saved parent; null when nothing was saved or the file cannot be read.</summary>
    public string? LoadLastParent()
    {
        var text = files.ReadAllText(FilePath);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty(LastParentKey, out var parent)
                && parent.ValueKind == JsonValueKind.String
                && parent.GetString() is { Length: > 0 } value
                    ? value
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void SaveLastParent(string parent) =>
        files.WriteAllText(FilePath, JsonSerializer.Serialize(new Dictionary<string, string> { [LastParentKey] = parent }));
}
