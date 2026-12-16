using System.Text.Json;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Localization;

/// <summary>The saved UI language in &lt;data-dir&gt;\settings.json (locale-setting, storage).</summary>
public sealed class AppSettingsTests
{
    private const string Data = @"C:\data";
    private const string File = @"C:\data\settings.json";

    private readonly FakeFileSystem _files = new();

    private AppSettings Create() => new(Data, _files);

    [Fact]
    [Trait("AC", "language.settings-file")]
    public void FilePath_IsSettingsJsonInTheDataFolder() => Assert.Equal(File, Create().FilePath);

    [Theory]
    [Trait("AC", "language.settings-file")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{not json")]
    [InlineData("[]")]
    [InlineData("""{"locale": "fr"}""")]
    [InlineData("""{"locale": 3}""")]
    [InlineData("""{"other": "en"}""")]
    public void NothingUsable_FollowsWindows(string? text)
    {
        if (text is not null)
        {
            _files.Files[File] = text;
        }

        Assert.Equal(LocaleChoice.System, Create().LoadLocale());
    }

    [Fact]
    [Trait("AC", "language.settings-file")]
    public void UnreadableFile_FollowsWindows()
    {
        var settings = new AppSettings(Data, new BrokenFileSystem(failRead: true));

        Assert.Equal(LocaleChoice.System, settings.LoadLocale());
    }

    [Theory]
    [Trait("AC", "language.settings-file")]
    [InlineData(LocaleChoice.English, "en")]
    [InlineData(LocaleChoice.TraditionalChinese, "zh-TW")]
    [InlineData(LocaleChoice.System, "system")]
    public void Save_WritesTheChoice_AndLoadReadsItBack(LocaleChoice choice, string value)
    {
        Create().SaveLocale(choice);

        using var document = JsonDocument.Parse(_files.Files[File]);
        Assert.Equal(value, document.RootElement.GetProperty("locale").GetString());
        Assert.Equal(choice, Create().LoadLocale());
    }

    [Fact]
    [Trait("AC", "language.settings-file")]
    public void FailedWrite_Throws_AndKeepsTheOldChoice()
    {
        var files = new BrokenFileSystem(failRead: false);
        files.Files[File] = """{"locale": "zh-TW"}""";
        var settings = new AppSettings(Data, files);

        Assert.Throws<IOException>(() => settings.SaveLocale(LocaleChoice.English));

        Assert.Equal(LocaleChoice.TraditionalChinese, settings.LoadLocale());
    }

    // Reads what it holds (or throws), and every write throws.
    private sealed class BrokenFileSystem(bool failRead) : IFileSystem
    {
        public Dictionary<string, string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool DirectoryExists(string path) => true;

        public bool FileExists(string path) => failRead || Files.ContainsKey(path);

        public bool DirectoryHasEntries(string path) => true;

        public string? ReadAllText(string path) =>
            failRead ? throw new IOException("The file is in use.") : Files.GetValueOrDefault(path);

        public void WriteAllText(string path, string text) => throw new IOException("The disk is full.");
    }
}
