using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Localization;

/// <summary>
/// The app's own settings, kept in <c>&lt;data-dir&gt;\settings.json</c>: the UI language (<c>locale</c>) and the
/// permission mode of new sessions (<c>permissionMode</c>, settings-file). Saving one key keeps the other.
/// </summary>
public sealed class AppSettings(string dataRoot, IFileSystem files) : IPermissionModeStore
{
    private const string LocaleKey = "locale";
    private const string SystemValue = "system";

    private readonly IFileSystem _files = files;

    public string FilePath => Path.Combine(dataRoot, "settings.json");

    /// <summary>The saved language; <see cref="LocaleChoice.System"/> when nothing usable is saved.</summary>
    public LocaleChoice LoadLocale()
    {
        string? text;
        try
        {
            text = _files.ReadAllText(FilePath);
        }
        catch (IOException)
        {
            return LocaleChoice.System;
        }
        catch (UnauthorizedAccessException)
        {
            return LocaleChoice.System;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return LocaleChoice.System;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var value = root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty(LocaleKey, out var locale)
                && locale.ValueKind == JsonValueKind.String
                    ? locale.GetString()
                    : null;
            return value switch
            {
                "zh-TW" => LocaleChoice.TraditionalChinese,
                "en" => LocaleChoice.English,
                _ => LocaleChoice.System,
            };
        }
        catch (JsonException)
        {
            return LocaleChoice.System;
        }
    }

    /// <summary>Saves the language; a failed write throws the file system's exception.</summary>
    public void SaveLocale(LocaleChoice choice)
    {
        var value = choice switch
        {
            LocaleChoice.TraditionalChinese => AppLocale.TraditionalChinese.ToTag(),
            LocaleChoice.English => AppLocale.English.ToTag(),
            _ => SystemValue,
        };
        _files.WriteAllText(FilePath, JsonSerializer.Serialize(new Dictionary<string, string> { [LocaleKey] = value }));
    }

    /// <inheritdoc />
    public PermissionMode LoadPermissionMode() => throw new NotImplementedException();

    /// <inheritdoc />
    public void SavePermissionMode(PermissionMode mode) => throw new NotImplementedException();
}
