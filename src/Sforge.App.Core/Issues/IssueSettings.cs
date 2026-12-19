using System.Text.Json;
using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Issues;

/// <summary>
/// The 只看指派給我 switch of each repository (mine-only-remembered, mine-only-store), kept in
/// <c>&lt;data-dir&gt;\issues.json</c> by the repository's full path.
/// </summary>
public sealed class IssueSettings(string dataRoot, IFileSystem files)
{
    private const string MineOnlyKey = "mineOnly";

    private readonly IFileSystem _files = files;

    public string FilePath => Path.Combine(dataRoot, "issues.json");

    /// <summary>The saved switch of <paramref name="repository"/>; false when nothing usable is saved.</summary>
    public bool LoadMineOnly(string repository) =>
        Load().TryGetValue(Key(repository), out var value) && value;

    /// <summary>Saves the switch of <paramref name="repository"/> and keeps the other repositories'.</summary>
    public void SaveMineOnly(string repository, bool value)
    {
        var all = Load();
        all[Key(repository)] = value;
        _files.WriteAllText(FilePath, JsonSerializer.Serialize(new Dictionary<string, Dictionary<string, bool>> { [MineOnlyKey] = all }));
    }

    private static string Key(string repository) => Path.GetFullPath(repository);

    // { "mineOnly": { "<repository>": true } }; a missing or broken file is empty.
    private Dictionary<string, bool> Load()
    {
        var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var text = _files.ReadAllText(FilePath);
        if (string.IsNullOrWhiteSpace(text))
        {
            return map;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(MineOnlyKey, out var mineOnly)
                && mineOnly.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in mineOnly.EnumerateObject())
                {
                    if (property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    {
                        map[property.Name] = property.Value.GetBoolean();
                    }
                }
            }
        }
        catch (JsonException)
        {
            map.Clear();
        }

        return map;
    }
}
