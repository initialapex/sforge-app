using System.Text.Json;
using System.Text.Json.Nodes;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Localization;

/// <summary>
/// The app's own settings, kept in <c>&lt;data-dir&gt;\settings.json</c>: the UI language (<c>locale</c>), the
/// permission mode of new sessions (<c>permissionMode</c>, settings-file), the model of new agents (<c>model</c>,
/// settings-key), what the Windows notices show (<c>noticeNamesOnly</c>, tray-options), whether the stage of the agents
/// is folded (<c>stageFolded</c>, fold-setting), and how long an idle claude runs (<c>idleStopMinutes</c>, idle-setting;
/// the developer writes it, no screen does). Saving one key keeps the others.
/// </summary>
public sealed class AppSettings(string dataRoot, IFileSystem files) : IPermissionModeStore
{
    private const string LocaleKey = "locale";
    private const string PermissionModeKey = "permissionMode";
    private const string ModelKey = "model";
    private const string NoticeNamesOnlyKey = "noticeNamesOnly";
    private const string StageFoldedKey = "stageFolded";
    private const string IdleStopMinutesKey = "idleStopMinutes";
    private const int DefaultIdleStopMinutes = 30;
    private const string SystemValue = "system";
    private const string DefaultModelValue = "default";

    private readonly IFileSystem _files = files;

    public string FilePath => Path.Combine(dataRoot, "settings.json");

    /// <summary>The saved language; <see cref="LocaleChoice.System"/> when nothing usable is saved.</summary>
    public LocaleChoice LoadLocale() => ReadString(LocaleKey) switch
    {
        "zh-TW" => LocaleChoice.TraditionalChinese,
        "en" => LocaleChoice.English,
        _ => LocaleChoice.System,
    };

    /// <summary>Saves the language; a failed write throws the file system's exception.</summary>
    public void SaveLocale(LocaleChoice choice)
    {
        var value = choice switch
        {
            LocaleChoice.TraditionalChinese => AppLocale.TraditionalChinese.ToTag(),
            LocaleChoice.English => AppLocale.English.ToTag(),
            _ => SystemValue,
        };
        WriteString(LocaleKey, value);
    }

    /// <inheritdoc />
    public PermissionMode LoadPermissionMode() => PermissionModes.Parse(ReadString(PermissionModeKey)) ?? PermissionMode.Auto;

    /// <inheritdoc />
    public void SavePermissionMode(PermissionMode mode) => WriteString(PermissionModeKey, mode.ToCliValue());

    /// <summary>The saved model of new agents; <see cref="AgentModel.Default"/> when nothing usable is saved.</summary>
    public AgentModel LoadModel() => AgentModels.Parse(ReadString(ModelKey)) ?? AgentModel.Default;

    /// <summary>Saves the model of new agents; a failed write throws the file system's exception.</summary>
    public void SaveModel(AgentModel model) => WriteString(ModelKey, model.ToCliValue() ?? DefaultModelValue);

    /// <summary>Whether the Windows notices show only the workspace's name; false when nothing is saved.</summary>
    public bool LoadNoticeNamesOnly() => ReadFlag(NoticeNamesOnlyKey);

    /// <summary>Saves whether the Windows notices show only the workspace's name; a failed write throws the file system's exception.</summary>
    public void SaveNoticeNamesOnly(bool only) => Write(NoticeNamesOnlyKey, only);

    /// <summary>Whether the developer folded the stage of the agents (fold-setting); false when nothing is saved.</summary>
    public bool LoadStageFolded() => ReadFlag(StageFoldedKey);

    /// <summary>Saves whether the stage is folded; a failed write throws the file system's exception.</summary>
    public void SaveStageFolded(bool folded) => Write(StageFoldedKey, folded);

    /// <summary>
    /// How long an idle claude runs before the app stops it (<c>idleStopMinutes</c>, idle-setting): 30 minutes when nothing
    /// usable is saved, null when it is 0 (never).
    /// </summary>
    public TimeSpan? LoadIdleStop()
    {
        var minutes = ReadObject() is { } settings && settings[IdleStopMinutesKey] is JsonValue value && value.TryGetValue<int>(out var saved) && saved >= 0
            ? saved
            : DefaultIdleStopMinutes;
        return minutes == 0 ? null : TimeSpan.FromMinutes(minutes);
    }

    private string? ReadString(string key) =>
        ReadObject() is { } settings && settings[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private bool ReadFlag(string key) =>
        ReadObject() is { } settings && settings[key] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    private void WriteString(string key, string value) => Write(key, value);

    // Sets one key and keeps every other key the file holds; an unreadable file starts over.
    private void Write(string key, JsonNode value)
    {
        var settings = ReadObject() ?? [];
        settings[key] = value;
        _files.WriteAllText(FilePath, settings.ToJsonString());
    }

    // The file's JSON object; null when there is no file or it holds no JSON object.
    private JsonObject? ReadObject()
    {
        string? text;
        try
        {
            text = _files.ReadAllText(FilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
