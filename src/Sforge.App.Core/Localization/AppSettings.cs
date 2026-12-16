using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Localization;

/// <summary>The app's own settings, kept in <c>&lt;data-dir&gt;\settings.json</c>: today only the UI language.</summary>
public sealed class AppSettings(string dataRoot, IFileSystem files)
{
    private readonly IFileSystem _files = files;

    public string FilePath => Path.Combine(dataRoot, "settings.json");

    /// <summary>The saved language; <see cref="LocaleChoice.System"/> when nothing usable is saved.</summary>
    public LocaleChoice LoadLocale() => throw new NotImplementedException();

    /// <summary>Saves the language; a failed write throws the file system's exception.</summary>
    public void SaveLocale(LocaleChoice choice) => throw new NotImplementedException();
}
